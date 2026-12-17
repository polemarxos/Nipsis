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

''' <summary>How the content of a file is overwritten before it is deleted.</summary>
Public Enum ShredMethod
    ''' <summary>1 pass of random data.</summary>
    Quick = 0
    ''' <summary>1 pass of zeros.</summary>
    Zeros = 1
    ''' <summary>DoD 5220.22-M: zeros, ones, random (3 passes).</summary>
    DoD3 = 2
    ''' <summary>DoD 5220.22-M ECE: the 3 DoD passes, random, the 3 DoD passes again (7 passes).</summary>
    DoD7 = 3
    ''' <summary>Peter Gutmann's 35 passes: 4 random, 27 fixed patterns, 4 random.</summary>
    Gutmann = 4
End Enum

''' <summary>
''' Deletes files so ordinary undelete tools cannot bring them back: the content is overwritten (with the chosen
''' method), the name is replaced with a random one, the file is cut to zero length and then deleted.
''' Links are only removed, never written through. On SSDs the drive itself may keep old copies of the data (wear
''' levelling), so there encrypting the file first is the stronger protection; one pass is enough on any modern drive.
''' </summary>
Public Module ShredderCore

    ''' <summary>A multiple of 3, so Gutmann's 3-byte patterns continue seamlessly from one buffer to the next.</summary>
    Private Const BufferSize As Integer = 3 * 349525

    ''' <summary>The passes of a method: each is a byte pattern to repeat, or Nothing for random data.</summary>
    Public Function Passes(method As ShredMethod) As List(Of Byte())
        Dim zeros As Byte() = {&H0}
        Dim ones As Byte() = {&HFF}
        Select Case method
            Case ShredMethod.Zeros
                Return New List(Of Byte()) From {zeros}
            Case ShredMethod.DoD3
                Return New List(Of Byte()) From {zeros, ones, Nothing}
            Case ShredMethod.DoD7
                Return New List(Of Byte()) From {zeros, ones, Nothing, Nothing, zeros, ones, Nothing}
            Case ShredMethod.Gutmann
                Dim l As New List(Of Byte())
                For i As Integer = 1 To 4
                    l.Add(Nothing)
                Next
                l.Add(New Byte() {&H55})
                l.Add(New Byte() {&HAA})
                l.Add(New Byte() {&H92, &H49, &H24})
                l.Add(New Byte() {&H49, &H24, &H92})
                l.Add(New Byte() {&H24, &H92, &H49})
                For v As Integer = 0 To &HFF Step &H11
                    l.Add(New Byte() {CByte(v)})
                Next
                l.Add(New Byte() {&H92, &H49, &H24})
                l.Add(New Byte() {&H49, &H24, &H92})
                l.Add(New Byte() {&H24, &H92, &H49})
                l.Add(New Byte() {&H6D, &HB6, &HDB})
                l.Add(New Byte() {&HB6, &HDB, &H6D})
                l.Add(New Byte() {&HDB, &H6D, &HB6})
                For i As Integer = 1 To 4
                    l.Add(Nothing)
                Next
                Return l
            Case Else
                Return New List(Of Byte()) From {Nothing}
        End Select
    End Function

    Public Function ShredPaths(paths As IEnumerable(Of String), method As ShredMethod,
                               Optional progress As Action(Of String) = Nothing, Optional ct As CancellationToken = Nothing) As ShredResult
        Dim res As New ShredResult()
        Dim plan As List(Of Byte()) = Passes(method)
        For Each p In paths
            ct.ThrowIfCancellationRequested()
            If Directory.Exists(p) Then
                ShredFolder(p, plan, res, progress, ct)
            ElseIf File.Exists(p) Then
                ShredOne(p, plan, res, progress, ct)
            End If
        Next
        Return res
    End Function

    Private Sub ShredFolder(folderPath As String, plan As List(Of Byte()), res As ShredResult, progress As Action(Of String), ct As CancellationToken)
        If (File.GetAttributes(folderPath) And FileAttributes.ReparsePoint) <> 0 Then
            ' a link to another folder: remove only the link, never what it points to
            Directory.Delete(folderPath)
            Return
        End If
        For Each f In Directory.GetFiles(folderPath)
            ShredOne(f, plan, res, progress, ct)
        Next
        For Each d In Directory.GetDirectories(folderPath)
            ShredFolder(d, plan, res, progress, ct)
        Next
        Try
            Dim renamed As String = Path.Combine(Path.GetDirectoryName(folderPath), RandomName(Path.GetFileName(folderPath).Length))
            Directory.Move(folderPath, renamed)
            Directory.Delete(renamed, False)
        Catch
            Try
                Directory.Delete(folderPath, False)
            Catch ex As Exception
                res.Failed.Add(folderPath)
            End Try
        End Try
    End Sub

    Private Sub ShredOne(file As String, plan As List(Of Byte()), res As ShredResult, progress As Action(Of String), ct As CancellationToken)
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
                    For Each pattern In plan
                        If pattern IsNot Nothing Then
                            For i As Integer = 0 To buf.Length - 1
                                buf(i) = pattern(i Mod pattern.Length)
                            Next
                        End If
                        fs.Position = 0
                        Dim left As Long = length
                        While left > 0
                            Dim n As Integer = CInt(Math.Min(buf.Length, left))
                            If pattern Is Nothing Then RandomNumberGenerator.Fill(buf.AsSpan(0, n))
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
