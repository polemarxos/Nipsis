Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Security.Cryptography
Imports System.Threading

Public Class ShredResult
    Public Property Files As Integer
    Public Property Bytes As Long
    Public Property Failed As New List(Of String)
End Class

''' <summary>
''' Deletes files so ordinary undelete tools cannot bring them back: the content is overwritten, the name is replaced
''' with a random one, the file is cut to zero length and then deleted.
''' On SSDs the drive itself may keep old copies of the data (wear levelling), so there encrypting the file first
''' is the stronger protection; one pass is enough on any modern drive.
''' </summary>
Public Module ShredderCore

    Private Const BufferSize As Integer = 1024 * 1024

    Public Function ShredPaths(paths As IEnumerable(Of String), passes As Integer,
                               Optional progress As Action(Of String) = Nothing, Optional ct As CancellationToken = Nothing) As ShredResult
        Dim res As New ShredResult()
        passes = Math.Clamp(passes, 1, 7)
        For Each p In paths
            ct.ThrowIfCancellationRequested()
            If Directory.Exists(p) Then
                ShredFolder(p, passes, res, progress, ct)
            ElseIf File.Exists(p) Then
                ShredOne(p, passes, res, progress, ct)
            End If
        Next
        Return res
    End Function

    Private Sub ShredFolder(dir As String, passes As Integer, res As ShredResult, progress As Action(Of String), ct As CancellationToken)
        If (File.GetAttributes(dir) And FileAttributes.ReparsePoint) <> 0 Then
            ' a link to another folder: remove only the link, never what it points to
            Directory.Delete(dir)
            Return
        End If
        For Each f In Directory.GetFiles(dir)
            ShredOne(f, passes, res, progress, ct)
        Next
        For Each d In Directory.GetDirectories(dir)
            ShredFolder(d, passes, res, progress, ct)
        Next
        Try
            Dim renamed As String = Path.Combine(Path.GetDirectoryName(dir), RandomName(Path.GetFileName(dir).Length))
            Directory.Move(dir, renamed)
            Directory.Delete(renamed, False)
        Catch
            Try
                Directory.Delete(dir, False)
            Catch ex As Exception
                res.Failed.Add(dir)
            End Try
        End Try
    End Sub

    Private Sub ShredOne(file As String, passes As Integer, res As ShredResult, progress As Action(Of String), ct As CancellationToken)
        ct.ThrowIfCancellationRequested()          ' Stop is honoured between files, never in the middle of one
        progress?.Invoke(file)
        Try
            Dim fi As New FileInfo(file)
            If (fi.Attributes And FileAttributes.ReparsePoint) <> 0 Then
                ' a symbolic link: writing into it would overwrite the file it points to. Only the link is removed.
                fi.Delete()
                res.Files += 1
                Return
            End If
            fi.Attributes = FileAttributes.Normal
            Dim length As Long = fi.Length
            If length > 0 Then
                Using fs As New FileStream(file, FileMode.Open, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough)
                    Dim buf(CInt(Math.Min(BufferSize, length)) - 1) As Byte
                    For pass As Integer = 1 To passes
                        ' pass 1 random; with more passes: zeros, ones and random again
                        Dim fill As Integer = If(passes = 1 OrElse pass = passes, -1, If(pass Mod 2 = 0, &HFF, 0))
                        If fill >= 0 Then Array.Fill(buf, CByte(fill))
                        fs.Position = 0
                        Dim left As Long = length
                        While left > 0
                            Dim n As Integer = CInt(Math.Min(buf.Length, left))
                            If fill < 0 Then RandomNumberGenerator.Fill(buf.AsSpan(0, n))
                            fs.Write(buf, 0, n)
                            left -= n
                        End While
                        fs.Flush(True)
                    Next
                    fs.SetLength(0)
                    fs.Flush(True)
                End Using
            End If
            Dim target As String = file
            For i As Integer = 1 To 3
                Dim renamed As String = Path.Combine(Path.GetDirectoryName(target), RandomName(Path.GetFileName(file).Length))
                If Not IO.File.Exists(renamed) Then
                    IO.File.Move(target, renamed)
                    target = renamed
                End If
            Next
            IO.File.Delete(target)
            res.Files += 1
            res.Bytes += length
        Catch ex As OperationCanceledException
            Throw
        Catch ex As Exception
            res.Failed.Add(file)
            Log.Write("Could not shred " & file, ex)
        End Try
    End Sub

    Private Function RandomName(length As Integer) As String
        Const chars As String = "abcdefghijklmnopqrstuvwxyz0123456789"
        length = Math.Clamp(length, 8, 40)
        Return New String(Enumerable.Range(0, length).Select(Function(i) chars(RandomNumberGenerator.GetInt32(chars.Length))).ToArray())
    End Function
End Module
