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
    <Fact>
    Public Sub EachFolderCanHaveItsOwnPatternAndDepth()
        Using d As New TestDir()
            d.File("Windows/MEMORY.DMP", "12345")
            d.File("Windows/other.log", "x")
            d.File("Windows/System32/MEMORY.DMP", "x")       ' "top": subfolders are not searched
            d.File("Crash/app.exe.123.dmp", "123")
            d.File("Crash/notes.txt", "x")
            Dim t As New CleanTarget With {.Id = "t", .Name = "t",
                .Folders = {Path.Combine(d.Path, "Windows") & "|MEMORY.DMP|top", Path.Combine(d.Path, "Crash") & "|*.dmp"}.ToList()}
            Dim scan = CleanerCore.Scan(t)
            Assert.Equal(2, scan.Files.Count)
            Assert.Equal(8, scan.Bytes)
            CleanerCore.Clean(scan)
            Assert.True(File.Exists(Path.Combine(d.Path, "Windows", "System32", "MEMORY.DMP")))
            Assert.True(File.Exists(Path.Combine(d.Path, "Crash", "notes.txt")))
        End Using
    End Sub

    <Fact>
    Public Sub ExcludedSubfoldersAreKept()
        Using d As New TestDir()
            d.File(".cache/pip-tool/a.bin", "aa")
            d.File(".cache/top.bin", "t")
            Dim model = d.File(".cache/huggingface/hub/model.safetensors", "model")
            Dim t As New CleanTarget With {.Id = "t", .Name = "t", .Folders = {Path.Combine(d.Path, ".cache")}.ToList(),
                                           .ExcludeFolders = CleanerCore.AiModelFolders.ToList()}
            Dim scan = CleanerCore.Scan(t)
            Assert.Equal(2, scan.Files.Count)
            CleanerCore.Clean(scan)
            Assert.True(File.Exists(model))
            Assert.False(Directory.Exists(Path.Combine(d.Path, ".cache", "pip-tool")))
            Assert.True(Directory.Exists(Path.Combine(d.Path, ".cache")))
        End Using
    End Sub

    <Fact>
    Public Sub ScanKeepsEveryFileSize()
        Using d As New TestDir()
            d.File("T/a.bin", "123")
            d.File("T/b.bin", "12345")
            Dim scan = CleanerCore.Scan(New CleanTarget With {.Id = "t", .Name = "t", .Folders = {Path.Combine(d.Path, "T")}.ToList()})
            Assert.Equal(scan.Files.Count, scan.Sizes.Count)
            Assert.Equal(8L, scan.Sizes.Sum())
        End Using
    End Sub

    <Fact>
    Public Sub DumpsAreNotCountedTwice()
        ' the WER folders belong to "Error reports"; "Memory dumps" must not list them again
        Dim dumps = CleanerCore.DefaultTargets().First(Function(x) x.Id = "dumps")
        Assert.DoesNotContain(dumps.Folders, Function(f) f.Contains("\WER"))
    End Sub

    <Fact>
    Public Sub UvKeepsItsPythonsAndTools()
        Dim uv = CleanerCore.DefaultTargets().First(Function(x) x.Id = "uv")
        Assert.Single(uv.Folders)
        Assert.EndsWith("uv\cache", uv.Folders(0))
    End Sub

    <Fact>
    Public Sub CustomFolderIsEmptiedButKept()
        Using d As New TestDir()
            Dim folder = Path.Combine(d.Path, "Mine")
            d.File("Mine/a.txt", "a")
            d.File("Mine/sub/b.txt", "bb")
            Dim t = CleanerCore.CustomTarget(folder)
            Assert.True(t.IsCustom)
            Dim scan = CleanerCore.Scan(t)
            Assert.Equal(2, scan.Files.Count)
            CleanerCore.Clean(scan)
            Assert.True(Directory.Exists(folder))
            Assert.Empty(Directory.GetFileSystemEntries(folder))
        End Using
    End Sub

    <Fact>
    Public Sub CustomFileOnlyThatFile()
        Using d As New TestDir()
            Dim f = d.File("Logs/big.log", "12345")
            Dim other = d.File("Logs/keep.log", "1")
            Dim scan = CleanerCore.Scan(CleanerCore.CustomTarget(f))
            Assert.Single(scan.Files)
            CleanerCore.Clean(scan)
            Assert.False(File.Exists(f))
            Assert.True(File.Exists(other))
        End Using
    End Sub

    <Fact>
    Public Sub SystemAndMainFoldersAreProtected()
        Assert.True(CleanerCore.IsProtectedPath(Path.GetPathRoot(Path.GetTempPath())))
        Assert.True(CleanerCore.IsProtectedPath(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)))
        Assert.True(CleanerCore.IsProtectedPath(""))
        Using d As New TestDir()
            Assert.False(CleanerCore.IsProtectedPath(Path.Combine(d.Path, "anything")))
        End Using
    End Sub
End Class
