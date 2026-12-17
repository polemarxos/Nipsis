Imports System.IO
Imports System.Text
Imports Xunit

Public Class FileToolsTests
    <Fact>
    Public Sub ShredderRemovesFilesAndFolders()
        Using d As New TestDir()
            Dim f = d.File("secret.txt", New String("x"c, 5000))
            d.File("dir/a.txt", "a")
            d.File("dir/sub/b.txt", "b")
            Dim res = ShredderCore.ShredPaths({f, Path.Combine(d.Path, "dir")}, ShredMethod.DoD3)
            Assert.Equal(3, res.Files)
            Assert.Empty(res.Failed)
            Assert.False(File.Exists(f))
            Assert.False(Directory.Exists(Path.Combine(d.Path, "dir")))
        End Using
    End Sub

    <Fact>
    Public Sub ShredderNeverWritesThroughALink()
        If OperatingSystem.IsWindows() Then Return     ' creating links needs extra rights on Windows
        Using d As New TestDir()
            Dim target = d.File("keep/important.txt", "do not touch")
            Dim link = Path.Combine(d.Path, "link.txt")
            File.CreateSymbolicLink(link, target)
            ShredderCore.ShredPaths({link}, ShredMethod.Quick)
            Assert.False(File.Exists(link))
            Assert.Equal("do not touch", File.ReadAllText(target))
        End Using
    End Sub

    <Fact>
    Public Sub ShredMethodsHaveTheRightPasses()
        Assert.Single(ShredderCore.Passes(ShredMethod.Quick))
        Assert.Single(ShredderCore.Passes(ShredMethod.Zeros))
        Assert.Equal(3, ShredderCore.Passes(ShredMethod.DoD3).Count)
        Assert.Equal(7, ShredderCore.Passes(ShredMethod.DoD7).Count)
        Assert.Equal(35, ShredderCore.Passes(ShredMethod.Gutmann).Count)
        For Each m As ShredMethod In [Enum].GetValues(GetType(ShredMethod))
            Using d As New TestDir()
                Dim f = d.File("x.bin", New String("x"c, 70000))
                Dim res = ShredderCore.ShredPaths({f}, m)
                Assert.Equal(1, res.Files)
                Assert.False(File.Exists(f))
            End Using
        Next
    End Sub

    <Fact>
    Public Sub DiskSpaceAddsUp()
        Using d As New TestDir()
            d.File("a/big.bin", New String("x"c, 3000))
            d.File("a/b/mid.txt", New String("x"c, 2000))
            d.File("c/small.txt", New String("x"c, 100))
            Dim res = DiskSpaceCore.Scan(Path.Combine(d.Path))
            Assert.Equal(5100, res.Root.Size - SettingsSize(d))
            Assert.Equal("big.bin", Path.GetFileName(res.LargestFiles(0).FullPath))
            Dim a = res.Root.Children.First(Function(c) c.Name = "a")
            Assert.Equal(5000, a.Size)
            Assert.Equal(2, a.FileCount)
            Assert.Equal(".txt", res.ByExtension.First(Function(x) x.Extension = ".txt").Extension)
            Assert.Equal(2100, res.ByExtension.First(Function(x) x.Extension = ".txt").Size)
        End Using
    End Sub

    Private Shared Function SettingsSize(d As TestDir) As Long
        Dim s = Path.Combine(d.Path, "_settings")
        If Not Directory.Exists(s) Then Return 0
        Return Directory.GetFiles(s, "*", SearchOption.AllDirectories).Sum(Function(f) New FileInfo(f).Length)
    End Function

    <Fact>
    Public Sub DuplicatesByContentNotByName()
        Using d As New TestDir()
            d.File("1/photo.jpg", "same content")
            d.File("2/copy of photo.jpg", "same content")
            d.File("3/other.jpg", "diff content")          ' same size, different content
            ' large files that only differ at the end (beyond the first 64 KB)
            Dim big As New String("y"c, 100000)
            d.File("4/big1.bin", big & "A")
            d.File("4/big2.bin", big & "B")
            d.File("4/big3.bin", big & "A")
            Dim groups = DuplicateCore.Find({d.Path}, 1)
            Assert.Equal(2, groups.Count)
            Assert.Contains(groups, Function(g) g.Files.Count = 2 AndAlso g.Files.All(Function(f) f.FullPath.Contains("photo")))
            Assert.Contains(groups, Function(g) g.Files.Count = 2 AndAlso g.Files.All(Function(f) Not f.FullPath.EndsWith("big2.bin")))
            Assert.Equal(100001, groups(0).Wasted)
        End Using
    End Sub

    <Fact>
    Public Sub ToolsFolderIsNextToTheApp()
        Assert.Equal(Path.Combine(AppContext.BaseDirectory, "tools"), AppTools.ToolsFolder())
    End Sub
End Class
