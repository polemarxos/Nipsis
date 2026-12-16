Imports System.Buffers.Binary
Imports System.IO
Imports System.Security.Cryptography
Imports System.Text
Imports System.Threading

''' <summary>
''' File encryption with a password: AES-256-GCM, key from PBKDF2-SHA256 (600,000 rounds, random salt).
''' The file is encrypted in 1 MB pieces; each piece carries its own authentication tag, so a wrong password, a
''' changed byte, reordered pieces or a cut-off file are all detected and nothing wrong is ever written as the result.
''' The original file name is stored inside the encrypted data.
''' File layout: "NIPSIS" 1(version) iterations(4) salt(16) noncePrefix(4) chunkSize(4) | pieces: data + tag(16)
''' </summary>
Public Module EncryptCore

    Public Const Extension As String = ".nipsis"
    Private ReadOnly Magic As Byte() = Encoding.ASCII.GetBytes("NIPSIS")
    Private Const Version As Byte = 1
    Private Const HeaderSize As Integer = 6 + 1 + 4 + 16 + 4 + 4
    Private Const TagSize As Integer = 16
    Public Const DefaultIterations As Integer = 600000
    Private Const DefaultChunk As Integer = 1024 * 1024

    Public Class WrongPasswordException
        Inherits Exception
        Public Sub New()
            MyBase.New(Lang.Tr("Wrong password, or the file is damaged."))
        End Sub
    End Class

    Public Function IsEncryptedFile(path As String) As Boolean
        Try
            Using fs As New FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)
                Dim b(5) As Byte
                Return fs.Read(b, 0, 6) = 6 AndAlso b.AsSpan().SequenceEqual(Magic)
            End Using
        Catch
            Return False
        End Try
    End Function

    Private Function DeriveKey(password As String, salt As Byte(), iterations As Integer) As Byte()
        Return Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, iterations, HashAlgorithmName.SHA256, 32)
    End Function

    Private Function Nonce(prefix As Byte(), counter As Long) As Byte()
        Dim n(11) As Byte
        Array.Copy(prefix, 0, n, 0, 4)
        BinaryPrimitives.WriteInt64BigEndian(n.AsSpan(4), counter)
        Return n
    End Function

    ''' <summary>Additional data of a piece: the file header, the piece number and whether it is the last one.</summary>
    Private Function Aad(header As Byte(), counter As Long, isLast As Boolean) As Byte()
        Dim a(header.Length + 8) As Byte
        Array.Copy(header, a, header.Length)
        BinaryPrimitives.WriteInt64BigEndian(a.AsSpan(header.Length), counter)
        a(header.Length + 8) = If(isLast, CByte(1), CByte(0))
        Return a
    End Function

    ''' <summary>Encrypts source into destination. The destination is written next to it first and renamed at the end.</summary>
    Public Sub EncryptFile(source As String, destination As String, password As String,
                           Optional progress As Action(Of Integer) = Nothing, Optional ct As CancellationToken = Nothing,
                           Optional iterations As Integer = DefaultIterations, Optional chunkSize As Integer = DefaultChunk)
        If String.IsNullOrEmpty(password) Then Throw New ArgumentException(Lang.Tr("Enter a password."))
        Dim header(HeaderSize - 1) As Byte
        Magic.CopyTo(header, 0)
        header(6) = Version
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(7), iterations)
        Dim salt As Byte() = RandomNumberGenerator.GetBytes(16)
        Dim prefix As Byte() = RandomNumberGenerator.GetBytes(4)
        salt.CopyTo(header, 11)
        prefix.CopyTo(header, 27)
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(31), chunkSize)
        Dim key As Byte() = DeriveKey(password, salt, iterations)

        ' what gets encrypted: name length (2) + name (UTF-8) + the file
        Dim nameBytes As Byte() = Encoding.UTF8.GetBytes(Path.GetFileName(source))
        If nameBytes.Length > 1000 Then nameBytes = Encoding.UTF8.GetBytes("file")
        Dim prefixData(1 + nameBytes.Length) As Byte
        BinaryPrimitives.WriteUInt16LittleEndian(prefixData, CUShort(nameBytes.Length))
        nameBytes.CopyTo(prefixData, 2)

        Dim tmp As String = destination & ".part"
        Try
            Using src As New FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16)
                Using plain As Stream = New ConcatStream(New MemoryStream(prefixData), src)
                    Using dst As New FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16)
                        Using gcm As New AesGcm(key, TagSize)
                            dst.Write(header, 0, header.Length)
                            Dim total As Long = prefixData.Length + src.Length
                            Dim done As Long = 0
                            Dim cur(chunkSize - 1) As Byte
                            Dim nxt(chunkSize - 1) As Byte
                            Dim curLen As Integer = ReadFull(plain, cur)
                            Dim counter As Long = 0
                            Dim cipher(chunkSize - 1) As Byte
                            Dim tag(TagSize - 1) As Byte
                            Do
                                ct.ThrowIfCancellationRequested()
                                Dim nxtLen As Integer = If(curLen = chunkSize, ReadFull(plain, nxt), 0)
                                Dim isLast As Boolean = nxtLen = 0
                                gcm.Encrypt(Nonce(prefix, counter), cur.AsSpan(0, curLen), cipher.AsSpan(0, curLen), tag, Aad(header, counter, isLast))
                                dst.Write(cipher, 0, curLen)
                                dst.Write(tag, 0, TagSize)
                                done += curLen
                                If total > 0 Then progress?.Invoke(CInt(done * 100 \ total))
                                If isLast Then Exit Do
                                Dim t = cur : cur = nxt : nxt = t
                                curLen = nxtLen
                                counter += 1
                            Loop
                        End Using
                    End Using
                End Using
            End Using
            File.Move(tmp, destination, True)
        Catch
            TryDelete(tmp)
            Throw
        Finally
            CryptographicOperations.ZeroMemory(key)
        End Try
    End Sub

    ''' <summary>Decrypts into outputFolder with the original file name (a number is added if it exists). Returns the new file.</summary>
    Public Function DecryptFile(source As String, outputFolder As String, password As String,
                                Optional progress As Action(Of Integer) = Nothing, Optional ct As CancellationToken = Nothing) As String
        Dim tmp As String = Path.Combine(outputFolder, "nipsis-" & Guid.NewGuid().ToString("N") & ".part")
        Dim originalName As String = ""
        Using src As New FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16)
            Dim header(HeaderSize - 1) As Byte
            If ReadFull(src, header) <> HeaderSize OrElse Not header.AsSpan(0, 6).SequenceEqual(Magic) Then
                Throw New InvalidDataException(Lang.Tr("This is not a file encrypted by Nipsis."))
            End If
            If header(6) <> Version Then Throw New InvalidDataException(Lang.Tr("This file was made by a newer Nipsis. Update Nipsis to open it."))
            Dim iterations As Integer = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(7))
            Dim chunkSize As Integer = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(31))
            If iterations < 1000 OrElse iterations > 10000000 OrElse chunkSize < 16 OrElse chunkSize > 64 * 1024 * 1024 Then
                Throw New InvalidDataException(Lang.Tr("The file is damaged."))
            End If
            Dim salt As Byte() = header.AsSpan(11, 16).ToArray()
            Dim prefix As Byte() = header.AsSpan(27, 4).ToArray()
            Dim key As Byte() = DeriveKey(password, salt, iterations)
            Try
                Using dst As New FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16)
                    Using gcm As New AesGcm(key, TagSize)
                        Dim pieceSize As Integer = chunkSize + TagSize
                        Dim cur(pieceSize - 1) As Byte
                        Dim nxt(pieceSize - 1) As Byte
                        Dim plain(chunkSize - 1) As Byte
                        Dim curLen As Integer = ReadFull(src, cur)
                        Dim counter As Long = 0
                        Dim total As Long = src.Length
                        Dim nameNeeded As Integer = -1
                        Dim nameBuf As New MemoryStream()
                        Do
                            ct.ThrowIfCancellationRequested()
                            If curLen < TagSize Then Throw New WrongPasswordException()
                            Dim nxtLen As Integer = If(curLen = pieceSize, ReadFull(src, nxt), 0)
                            Dim isLast As Boolean = nxtLen = 0
                            Dim dataLen As Integer = curLen - TagSize
                            Try
                                gcm.Decrypt(Nonce(prefix, counter), cur.AsSpan(0, dataLen), cur.AsSpan(dataLen, TagSize), plain.AsSpan(0, dataLen), Aad(header, counter, isLast))
                            Catch ex As CryptographicException
                                Throw New WrongPasswordException()
                            End Try
                            ' the first bytes are the original name
                            Dim offset As Integer = 0
                            While nameNeeded <> 0 AndAlso offset < dataLen
                                If nameNeeded < 0 Then
                                    nameBuf.WriteByte(plain(offset))
                                    offset += 1
                                    If nameBuf.Length = 2 Then
                                        nameNeeded = BinaryPrimitives.ReadUInt16LittleEndian(nameBuf.ToArray())
                                        nameBuf.SetLength(0)
                                        If nameNeeded = 0 Then Exit While
                                    End If
                                Else
                                    Dim take As Integer = Math.Min(nameNeeded, dataLen - offset)
                                    nameBuf.Write(plain, offset, take)
                                    offset += take
                                    nameNeeded -= take
                                    If nameNeeded = 0 Then originalName = Encoding.UTF8.GetString(nameBuf.ToArray())
                                End If
                            End While
                            dst.Write(plain, offset, dataLen - offset)
                            progress?.Invoke(CInt(Math.Min(100, src.Position * 100 \ Math.Max(1, total))))
                            If isLast Then Exit Do
                            Dim t = cur : cur = nxt : nxt = t
                            curLen = nxtLen
                            counter += 1
                        Loop
                        If nameNeeded <> 0 Then Throw New WrongPasswordException()
                    End Using
                End Using
            Catch
                TryDelete(tmp)
                Throw
            Finally
                CryptographicOperations.ZeroMemory(key)
            End Try
        End Using
        Dim safeName As String = SafeFileName(originalName, Path.GetFileNameWithoutExtension(source))
        Dim dest As String = UniquePath(Path.Combine(outputFolder, safeName))
        File.Move(tmp, dest)
        Return dest
    End Function

    ''' <summary>Keeps only the file name part (no folders, no invalid characters).</summary>
    Public Function SafeFileName(name As String, fallback As String) As String
        Dim n As String = Path.GetFileName(If(name, "").Replace("\"c, "/"c))
        For Each c In Path.GetInvalidFileNameChars()
            n = n.Replace(c, "_"c)
        Next
        n = n.Trim().TrimEnd("."c)
        If n = "" OrElse n = "." OrElse n = ".." Then n = If(String.IsNullOrWhiteSpace(fallback), "decrypted", fallback)
        Return n
    End Function

    ''' <summary>"a.txt" -> "a (2).txt" when a.txt exists.</summary>
    Public Function UniquePath(p As String) As String
        If Not File.Exists(p) AndAlso Not Directory.Exists(p) Then Return p
        Dim dir As String = Path.GetDirectoryName(p)
        Dim name As String = Path.GetFileNameWithoutExtension(p)
        Dim ext As String = Path.GetExtension(p)
        For i As Integer = 2 To 9999
            Dim c As String = Path.Combine(dir, name & " (" & i & ")" & ext)
            If Not File.Exists(c) AndAlso Not Directory.Exists(c) Then Return c
        Next
        Return Path.Combine(dir, name & " " & Guid.NewGuid().ToString("N") & ext)
    End Function

    Private Function ReadFull(s As Stream, buf As Byte()) As Integer
        Dim total As Integer = 0
        While total < buf.Length
            Dim n As Integer = s.Read(buf, total, buf.Length - total)
            If n <= 0 Then Exit While
            total += n
        End While
        Return total
    End Function

    Private Sub TryDelete(p As String)
        Try
            If File.Exists(p) Then File.Delete(p)
        Catch
        End Try
    End Sub

    ''' <summary>Reads one stream, then another.</summary>
    Private Class ConcatStream
        Inherits Stream
        Private ReadOnly _a As Stream, _b As Stream
        Public Sub New(a As Stream, b As Stream)
            _a = a : _b = b
        End Sub
        Public Overrides Function Read(buffer() As Byte, offset As Integer, count As Integer) As Integer
            Dim n As Integer = _a.Read(buffer, offset, count)
            If n > 0 Then Return n
            Return _b.Read(buffer, offset, count)
        End Function
        Public Overrides ReadOnly Property CanRead As Boolean = True
        Public Overrides ReadOnly Property CanSeek As Boolean = False
        Public Overrides ReadOnly Property CanWrite As Boolean = False
        Public Overrides ReadOnly Property Length As Long
            Get
                Throw New NotSupportedException()
            End Get
        End Property
        Public Overrides Property Position As Long
            Get
                Throw New NotSupportedException()
            End Get
            Set(value As Long)
                Throw New NotSupportedException()
            End Set
        End Property
        Public Overrides Sub Flush()
        End Sub
        Public Overrides Function Seek(offset As Long, origin As SeekOrigin) As Long
            Throw New NotSupportedException()
        End Function
        Public Overrides Sub SetLength(value As Long)
            Throw New NotSupportedException()
        End Sub
        Public Overrides Sub Write(buffer() As Byte, offset As Integer, count As Integer)
            Throw New NotSupportedException()
        End Sub
    End Class
End Module
