Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Security.Cryptography
Imports System.Threading

Public Class DuplicateGroup
    Public Property Size As Long
    Public Property Hash As String = ""
    Public Property Files As New List(Of FileEntry)
    ''' <summary>Space freed when all copies but the largest are removed (all copies have the same size when content or size is compared).</summary>
    Public ReadOnly Property Wasted As Long
        Get
            If Files.Count < 2 Then Return 0
            Return Files.Sum(Function(f) f.Size) - Files.Max(Function(f) f.Size)
        End Get
    End Property
End Class

''' <summary>What makes two files "the same", and which files are looked at.</summary>
Public Class DuplicateOptions
    Public Property SameName As Boolean
    Public Property SameSize As Boolean
    Public Property SameTime As Boolean
    ''' <summary>Byte-for-byte the same (implies same size). The safe choice: only then are the files really copies.</summary>
    Public Property SameContent As Boolean = True
    Public Property MinBytes As Long = 1024
    ''' <summary>Extensions to look at, without dot, lower case ("jpg"); empty = every file.</summary>
    Public Property Extensions As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
    ''' <summary>Folders (and everything under them) that are skipped.</summary>
    Public Property ExcludeFolders As New List(Of String)
    ''' <summary>Search inside every subfolder too (False = only the files directly in the chosen folders).</summary>
    Public Property IncludeSubfolders As Boolean = True
    ''' <summary>Similar pictures: compared by how they look (resized, recompressed, rotated copies), not by bytes.</summary>
    Public Property SimilarPictures As Boolean
    ''' <summary>0 very close, 1 close, 2 loose.</summary>
    Public Property SimilarLevel As Integer = 1

    ''' <summary>At least one way of comparing must be on; same content is used when none is.</summary>
    Public ReadOnly Property AnyCriterion As Boolean
        Get
            Return SameName OrElse SameSize OrElse SameTime OrElse SameContent OrElse SimilarPictures
        End Get
    End Property
End Class

''' <summary>
''' Finds duplicate files. By content: files are first grouped by size, then by a hash of their first 64 KB,
''' and only the remaining candidates are read completely (SHA-256), so a large drive is checked quickly.
''' It can also match by name, size and modified time only (fast, but such files are not necessarily copies).
''' </summary>
''' <summary>What a search looked at, to explain an empty result.</summary>
Public Class DuplicateStats
    Public Property Folders As Integer
    Public Property Compared As Integer
    Public Property TooSmall As Integer
    Public Property OtherType As Integer
    Public Property UnreadableFolders As Integer
    Public Property Candidates As Integer
    Public Property Unreadable As Integer
End Class

Public Module DuplicateCore

    Private Const PartialBytes As Integer = 64 * 1024

    ''' <summary>Common file types, for the options window: name and extensions.</summary>
    Public ReadOnly FileTypeGroups As (Name As String, Extensions As String)() = {
        ("Pictures", "jpg jpeg png gif bmp tif tiff webp heic heif raw cr2 cr3 nef arw dng orf rw2 psd svg ico"),
        ("Music", "mp3 flac wav m4a aac ogg opus wma aiff ape"),
        ("Videos", "mp4 mkv avi mov wmv m4v webm mpg mpeg ts m2ts 3gp flv"),
        ("Documents", "pdf doc docx xls xlsx ppt pptx odt ods odp txt rtf epub csv"),
        ("Archives and disk images", "zip rar 7z tar gz bz2 xz iso img"),
        ("Programs and installers", "exe msi msix appx apk")}

    ''' <summary>"*.jpg; .PNG, mp3" -> {"jpg", "png", "mp3"}.</summary>
    Public Function ParseExtensions(s As String) As List(Of String)
        Return If(s, "").Split({" "c, ";"c, ","c, "|"c}, StringSplitOptions.RemoveEmptyEntries) _
            .Select(Function(x) x.Trim().TrimStart("*"c).TrimStart("."c).ToLowerInvariant()) _
            .Where(Function(x) x <> "" AndAlso x <> "*" AndAlso Not x.Contains("*"c)).Distinct().ToList()
    End Function

    Public Function Find(folders As IEnumerable(Of String), minSize As Long,
                         Optional progress As Action(Of String, Integer) = Nothing, Optional ct As CancellationToken = Nothing) As List(Of DuplicateGroup)
        Return Find(folders, New DuplicateOptions With {.MinBytes = minSize}, progress, ct)
    End Function

    Private Function IsExcluded(path As String, excluded As List(Of String)) As Boolean
        For Each x In excluded
            If path.Equals(x, StringComparison.OrdinalIgnoreCase) OrElse
               path.StartsWith(x & IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) Then Return True
        Next
        Return False
    End Function

    ''' <summary>Every file in the folders (once each), without the skipped folders, types and sizes.</summary>
    Public Function ListFiles(folders As IEnumerable(Of String), o As DuplicateOptions, progress As Action(Of String, Integer), ct As CancellationToken,
                               stats As DuplicateStats) As List(Of FileEntry)
        Dim excluded = o.ExcludeFolders.Where(Function(x) Not String.IsNullOrWhiteSpace(x)) _
            .Select(Function(x) IO.Path.TrimEndingDirectorySeparator(IO.Path.GetFullPath(x))).ToList()
        Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
        Dim result As New List(Of FileEntry)
        Dim opts As New EnumerationOptions With {.RecurseSubdirectories = False, .IgnoreInaccessible = True,
                                                 .AttributesToSkip = FileAttributes.ReparsePoint Or FileAttributes.System}
        Dim minSize As Long = Math.Max(1, o.MinBytes)
        For Each folder In folders
            If Not Directory.Exists(folder) Then Continue For
            ' walked folder by folder, so a skipped folder is never even opened
            Dim pending As New Stack(Of String)
            pending.Push(IO.Path.GetFullPath(folder))
            While pending.Count > 0
                ct.ThrowIfCancellationRequested()
                Dim cur As String = pending.Pop()
                If IsExcluded(IO.Path.TrimEndingDirectorySeparator(cur), excluded) Then Continue While
                Dim di As New DirectoryInfo(cur)
                stats.Folders += 1
                Try
                    If o.IncludeSubfolders Then
                        For Each sd In di.EnumerateDirectories("*", opts)
                            pending.Push(sd.FullName)
                        Next
                    End If
                    For Each fi In di.EnumerateFiles("*", opts)
                        If o.Extensions.Count > 0 AndAlso Not o.Extensions.Contains(fi.Extension.TrimStart("."c)) Then
                            stats.OtherType += 1
                            Continue For
                        End If
                        If fi.Length < minSize Then
                            stats.TooSmall += 1
                            Continue For
                        End If
                        If Not seen.Add(fi.FullName) Then Continue For
                        result.Add(New FileEntry With {.FullPath = fi.FullName, .Size = fi.Length, .Modified = fi.LastWriteTime})
                        If result.Count Mod 500 = 0 Then progress?.Invoke(cur, 0)
                    Next
                Catch ex As Exception When TypeOf ex IsNot OperationCanceledException
                    ' a folder that can't be read is skipped
                    stats.UnreadableFolders += 1
                End Try
            End While
        Next
        stats.Compared = result.Count
        Return result
    End Function

    ''' <summary>The part of the match that needs no reading: name, size, time (each only when chosen).</summary>
    Friend Function QuickKey(f As FileEntry, o As DuplicateOptions) As String
        Dim parts As New List(Of String)
        If o.SameName Then parts.Add(IO.Path.GetFileName(f.FullPath).ToLowerInvariant())
        If o.SameSize OrElse o.SameContent Then parts.Add(f.Size.ToString())
        ' to the second: copies on FAT/exFAT drives and in some archives keep only 2-second times
        If o.SameTime Then parts.Add((f.Modified.Ticks \ (TimeSpan.TicksPerSecond * 2)).ToString())
        Return String.Join("|", parts)
    End Function

    Public Function Find(folders As IEnumerable(Of String), o As DuplicateOptions,
                         Optional progress As Action(Of String, Integer) = Nothing, Optional ct As CancellationToken = Nothing,
                         Optional stats As DuplicateStats = Nothing) As List(Of DuplicateGroup)
        If stats Is Nothing Then stats = New DuplicateStats()
        If Not o.AnyCriterion Then o.SameContent = True
        ' 1. every file, by what can be compared without reading it
        Dim byKey As New Dictionary(Of String, List(Of FileEntry))
        For Each f In ListFiles(folders, o, progress, ct, stats)
            Dim k As String = QuickKey(f, o)
            Dim l As List(Of FileEntry) = Nothing
            If Not byKey.TryGetValue(k, l) Then
                l = New List(Of FileEntry)
                byKey(k) = l
            End If
            l.Add(f)
        Next

        Dim candidates = byKey.Values.Where(Function(l) l.Count > 1).ToList()
        stats.Candidates = candidates.Sum(Function(l) l.Count)
        Dim groups As New List(Of DuplicateGroup)
        If Not o.SameContent Then
            For Each l In candidates
                groups.Add(New DuplicateGroup With {.Size = l.Max(Function(f) f.Size), .Files = l})
            Next
        Else
            Dim totalCandidates As Integer = candidates.Sum(Function(l) l.Count)
            Dim done As Integer = 0
            For Each sameSize In candidates
                ' 2. by the first 64 KB
                Dim byPartial As New Dictionary(Of String, List(Of FileEntry))
                For Each f In sameSize
                    ct.ThrowIfCancellationRequested()
                    Dim h As String = HashFile(f.FullPath, PartialBytes)
                    done += 1
                    If h Is Nothing Then
                        stats.Unreadable += 1
                        Continue For
                    End If
                    Dim l As List(Of FileEntry) = Nothing
                    If Not byPartial.TryGetValue(h, l) Then
                        l = New List(Of FileEntry)
                        byPartial(h) = l
                    End If
                    l.Add(f)
                    progress?.Invoke(f.FullPath, Math.Max(1, CInt(done * 100L \ Math.Max(1, totalCandidates))))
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
                        If h Is Nothing Then
                            stats.Unreadable += 1
                            Continue For
                        End If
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
        End If
        For Each g In groups
            ' the oldest copy first: that one is usually the original
            g.Files.Sort(Function(a, b) a.Modified.CompareTo(b.Modified))
        Next
        Return groups.OrderByDescending(Function(g) g.Wasted).ThenByDescending(Function(g) g.Files.Count).ToList()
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
