Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Threading

Public Class FolderNode
    Public Property Name As String = ""
    Public Property FullPath As String = ""
    ''' <summary>Size of everything inside, subfolders included.</summary>
    Public Property Size As Long
    Public Property FileCount As Long
    Public Property Children As New List(Of FolderNode)
    ''' <summary>Size of the files directly in this folder.</summary>
    Public Property OwnFilesSize As Long
End Class

Public Class FileEntry
    Public Property FullPath As String = ""
    Public Property Size As Long
    Public Property Modified As DateTime
    ''' <summary>Pictures (similar-picture search): size in pixels, after the camera's rotation.</summary>
    Public Property Width As Integer
    Public Property Height As Integer
End Class

Public Class ExtensionStat
    Public Property Extension As String = ""
    Public Property Size As Long
    Public Property Count As Long
End Class

Public Class DiskScanResult
    Public Property Root As FolderNode
    Public Property LargestFiles As New List(Of FileEntry)
    Public Property ByExtension As New List(Of ExtensionStat)
    Public Property SkippedFolders As Integer
End Class

''' <summary>Works out what takes up the space in a folder or a whole drive. Only reads; never changes anything.</summary>
Public Module DiskSpaceCore

    Public Function Scan(root As String, Optional topFiles As Integer = 200,
                         Optional progress As Action(Of String, Long) = Nothing, Optional ct As CancellationToken = Nothing) As DiskScanResult
        Dim res As New DiskScanResult()
        Dim largest As New PriorityQueue(Of FileEntry, Long)()
        Dim ext As New Dictionary(Of String, ExtensionStat)(StringComparer.OrdinalIgnoreCase)
        Dim scanned As Long = 0
        Dim lastReport As DateTime = DateTime.MinValue
        Dim rootPath As String = Path.GetFullPath(root)
        Dim name As String = Path.GetFileName(Path.TrimEndingDirectorySeparator(rootPath))
        If name = "" Then name = rootPath
        res.Root = New FolderNode With {.Name = name, .FullPath = rootPath}

        ' depth-first without recursion (very deep folders can't overflow the stack)
        Dim stack As New Stack(Of FolderNode)
        stack.Push(res.Root)
        Dim order As New List(Of FolderNode)
        While stack.Count > 0
            ct.ThrowIfCancellationRequested()
            Dim node As FolderNode = stack.Pop()
            order.Add(node)
            Dim di As New DirectoryInfo(node.FullPath)
            Try
                For Each info In di.EnumerateFileSystemInfos()
                    If (info.Attributes And FileAttributes.ReparsePoint) <> 0 Then Continue For   ' links are not followed
                    If TypeOf info Is DirectoryInfo Then
                        Dim child As New FolderNode With {.Name = info.Name, .FullPath = info.FullName}
                        node.Children.Add(child)
                        stack.Push(child)
                    Else
                        Dim fi As FileInfo = DirectCast(info, FileInfo)
                        Dim len As Long = fi.Length
                        node.OwnFilesSize += len
                        node.FileCount += 1
                        scanned += len
                        largest.Enqueue(New FileEntry With {.FullPath = fi.FullName, .Size = len, .Modified = fi.LastWriteTime}, len)
                        If largest.Count > topFiles Then largest.Dequeue()
                        Dim e As String = fi.Extension.ToLowerInvariant()
                        If e = "" Then e = "(none)"
                        Dim st As ExtensionStat = Nothing
                        If Not ext.TryGetValue(e, st) Then
                            st = New ExtensionStat With {.Extension = e}
                            ext(e) = st
                        End If
                        st.Size += len
                        st.Count += 1
                    End If
                Next
            Catch ex As OperationCanceledException
                Throw
            Catch
                res.SkippedFolders += 1
            End Try
            If progress IsNot Nothing AndAlso (DateTime.UtcNow - lastReport).TotalMilliseconds > 150 Then
                lastReport = DateTime.UtcNow
                progress(node.FullPath, scanned)
            End If
        End While

        ' add up sizes from the deepest folders upwards
        For i As Integer = order.Count - 1 To 0 Step -1
            Dim n As FolderNode = order(i)
            n.Size = n.OwnFilesSize + n.Children.Sum(Function(c) c.Size)
            n.FileCount += n.Children.Sum(Function(c) c.FileCount)
            n.Children.Sort(Function(a, b) b.Size.CompareTo(a.Size))
        Next

        Dim files As New List(Of FileEntry)
        While largest.Count > 0
            files.Add(largest.Dequeue())
        End While
        files.Reverse()
        res.LargestFiles = files
        res.ByExtension = ext.Values.OrderByDescending(Function(x) x.Size).ToList()
        Return res
    End Function

    ''' <summary>Fixed and removable drives that are ready, with their free and total space.</summary>
    Public Function Drives() As List(Of DriveInfo)
        Return DriveInfo.GetDrives().Where(Function(d) d.IsReady AndAlso (d.DriveType = DriveType.Fixed OrElse d.DriveType = DriveType.Removable)).ToList()
    End Function
End Module
