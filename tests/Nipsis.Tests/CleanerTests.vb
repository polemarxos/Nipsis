Imports System.IO
Imports Xunit

Public Class CleanerTests
    <Fact>
    Public Sub WildcardFoldersAreExpanded()
        Using d As New TestDir()
            d.File("User Data/Default/Cache/a.bin", "x")
            d.File("User Data/Profile 1/Cache/b.bin", "x")
            d.File("User Data/Profile 2/Other/c.bin", "x")
            Dim found = CleanerCore.ExpandFolders(Path.Combine(d.Path, "User Data", "*", "Cache"))
            Assert.Equal(2, found.Count)
        End Using
    End Sub

    <Fact>
    Public Sub OnlyFullPathsAndKnownVariables()
        Assert.Empty(CleanerCore.ExpandFolders("relative/folder"))
        Assert.Empty(CleanerCore.ExpandFolders("%NIPSIS_NO_SUCH_VARIABLE%/x"))
    End Sub

    <Fact>
    Public Sub RecentFilesAreKeptAndEmptyFoldersRemoved()
        Using d As New TestDir()
            Dim root = Path.Combine(d.Path, "Temp")
            d.File("Temp/old.tmp", "old old", 48)
            d.File("Temp/sub/old2.tmp", "old", 48)
            d.File("Temp/new.tmp", "new")
            Dim t As New CleanTarget With {.Id = "t", .Name = "t", .Folders = {root}.ToList(), .MinAgeHours = 24}
            Dim scan = CleanerCore.Scan(t)
            Assert.Equal(2, scan.Files.Count)
            Assert.Equal(10, scan.Bytes)
            Dim res = CleanerCore.Clean(scan)
            Assert.Equal(2, res.Deleted)
            Assert.Equal(10, res.FreedBytes)
            Assert.True(File.Exists(Path.Combine(root, "new.tmp")))
            Assert.False(Directory.Exists(Path.Combine(root, "sub")))
            Assert.True(Directory.Exists(root))
        End Using
    End Sub

    <Fact>
    Public Sub PatternLimitsTheFiles()
        Using d As New TestDir()
            d.File("Explorer/thumbcache_32.db", "1234")
            d.File("Explorer/iconcache_32.db", "1234")
            Dim t As New CleanTarget With {.Id = "t", .Name = "t", .Folders = {Path.Combine(d.Path, "Explorer")}.ToList(),
                                           .Pattern = "thumbcache_*.db", .Recursive = False}
            Assert.Single(CleanerCore.Scan(t).Files)
        End Using
    End Sub

    <Fact>
    Public Sub LinkedFoldersAreNotFollowed()
        If OperatingSystem.IsWindows() Then Return     ' creating links needs extra rights on Windows
        Using d As New TestDir()
            Dim outside = d.File("Outside/keep.txt", "keep me", 48)
            Directory.CreateDirectory(Path.Combine(d.Path, "Temp"))
            Directory.CreateSymbolicLink(Path.Combine(d.Path, "Temp", "link"), Path.Combine(d.Path, "Outside"))
            Dim t As New CleanTarget With {.Id = "t", .Name = "t", .Folders = {Path.Combine(d.Path, "Temp")}.ToList()}
            CleanerCore.Clean(CleanerCore.Scan(t))
            Assert.True(File.Exists(outside))
        End Using
    End Sub

    <Fact>
    Public Sub DefaultTargetsHaveUniqueIds()
        Dim ids = CleanerCore.DefaultTargets().Select(Function(t) t.Id).ToList()
        Assert.Equal(ids.Count, ids.Distinct().Count())
    End Sub
End Class
