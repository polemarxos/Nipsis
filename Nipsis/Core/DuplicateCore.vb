Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Security.Cryptography
Imports System.Threading

Public Class DuplicateGroup
    Public Property Size As Long
    Public Property Hash As String = ""
    Public Property Files As New List(Of FileEntry)
    ''' <summary>Space freed when all copies but one are removed.</summary>
    Public ReadOnly Property Wasted As Long
        Get
            Return Size * Math.Max(0, Files.Count - 1)
        End Get
    End Property
End Class

''' <summary>
''' Finds files with exactly the same content. Files are first grouped by size, then by a hash of their first 64 KB,
''' and only the remaining candidates are read completely (SHA-256), so a large drive is checked quickly.
''' </summary>
Public Module DuplicateCore

    Private Const PartialBytes As Integer = 64 * 1024

    Public Function Find(folders As IEnumerable(Of String), minSize As Long,
                         Optional progress As Action(Of String, Integer) = Nothing, Optional ct As CancellationToken = Nothing) As List(Of DuplicateGroup)
        ' 1. every file, by size
        Dim bySize As New Dictionary(Of Long, List(Of FileEntry))
        Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Dim opts As New EnumerationOptions With {.RecurseSubdirectories = True, .IgnoreInaccessible = True,
                                                 .AttributesToSkip = FileAttributes.ReparsePoint Or FileAttributes.System}
        Dim count As Integer = 0
        For Each folder In folders
            If Not Directory.Exists(folder) Then Continue For
            For Each fi In New DirectoryInfo(folder).EnumerateFiles("*", opts)
                ct.ThrowIfCancellationRequested()
                If fi.Length < Math.Max(1, minSize) Then Continue For
                If Not seen.Add(fi.FullName) Then Continue For
                Dim l As List(Of FileEntry) = Nothing
                If Not bySize.TryGetValue(fi.Length, l) Then
                    l = New List(Of FileEntry)
                    bySize(fi.Length) = l
                End If
                l.Add(New FileEntry With {.FullPath = fi.FullName, .Size = fi.Length, .Modified = fi.LastWriteTime})
                count += 1
                If count Mod 500 = 0 Then progress?.Invoke(fi.DirectoryName, 0)
            Next
        Next

        Dim candidates = bySize.Values.Where(Function(l) l.Count > 1).ToList()
        Dim totalCandidates As Integer = candidates.Sum(Function(l) l.Count)
        Dim done As Integer = 0
        Dim groups As New List(Of DuplicateGroup)

        For Each sameSize In candidates
            ' 2. by the first 64 KB
            Dim byPartial As New Dictionary(Of String, List(Of FileEntry))
            For Each f In sameSize
                ct.ThrowIfCancellationRequested()
                Dim h As String = HashFile(f.FullPath, PartialBytes)
                done += 1
                If h Is Nothing Then Continue For
                Dim l As List(Of FileEntry) = Nothing
                If Not byPartial.TryGetValue(h, l) Then
                    l = New List(Of FileEntry)
                    byPartial(h) = l
                End If
                l.Add(f)
                progress?.Invoke(f.FullPath, CInt(done * 100L \ Math.Max(1, totalCandidates)))
            Next
            ' 3. the whole file (not needed when the first 64 KB already were the whole file)
            For Each part In byPartial.Values.Where(Function(l) l.Count > 1)
                If part(0).Size <= PartialBytes Then
                    groups.Add(New DuplicateGroup With {.Size = part(0).Size, .Files = part})
                    Continue For
                End If
                Dim byFull As New Dictionary(Of String, List(Of FileEntry))
                For Each f In part
                    ct.ThrowIfCancellationRequested()
                    Dim h As String = HashFile(f.FullPath, -1)
                    If h Is Nothing Then Continue For
                    Dim l As List(Of FileEntry) = Nothing
                    If Not byFull.TryGetValue(h, l) Then
                        l = New List(Of FileEntry)
                        byFull(h) = l
                    End If
                    l.Add(f)
                Next
                For Each kv In byFull.Where(Function(x) x.Value.Count > 1)
                    groups.Add(New DuplicateGroup With {.Size = kv.Value(0).Size, .Hash = kv.Key, .Files = kv.Value})
                Next
            Next
        Next
        For Each g In groups
            ' the oldest copy first: that one is usually the original
            g.Files.Sort(Function(a, b) a.Modified.CompareTo(b.Modified))
        Next
        Return groups.OrderByDescending(Function(g) g.Wasted).ToList()
    End Function

    ''' <summary>SHA-256 of the first maxBytes (or the whole file when maxBytes &lt; 0); Nothing when it can't be read.</summary>
    Public Function HashFile(path As String, maxBytes As Integer) As String
        Try
            Using fs As New FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite Or FileShare.Delete, 1 << 16)
                If maxBytes < 0 Then Return Convert.ToHexString(SHA256.HashData(fs))
                Dim buf(maxBytes - 1) As Byte
                Dim total As Integer = 0
                While total < maxBytes
                    Dim n As Integer = fs.Read(buf, total, maxBytes - total)
                    If n <= 0 Then Exit While
                    total += n
                End While
                Return Convert.ToHexString(SHA256.HashData(buf.AsSpan(0, total)))
            End Using
        Catch
            Return Nothing
        End Try
    End Function
End Module
