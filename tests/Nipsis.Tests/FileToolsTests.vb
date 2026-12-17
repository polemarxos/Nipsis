Imports System.IO
Imports System.Text
Imports Xunit

Public Class FileToolsTests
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
    Public Sub DuplicatesSkipFoldersAndTypes()
        Using d As New TestDir()
            d.File("a/x.jpg", "same") : d.File("b/y.jpg", "same") : d.File("skip/z.jpg", "same")
            d.File("a/x.txt", "text") : d.File("b/y.txt", "text")
            Dim o As New DuplicateOptions With {.MinBytes = 0, .ExcludeFolders = New List(Of String) From {Path.Combine(d.Path, "skip")}}
            o.Extensions.Add("jpg")
            Dim g = Assert.Single(DuplicateCore.Find({d.Path}, o))
            Assert.Equal(2, g.Files.Count)
            Assert.DoesNotContain(g.Files, Function(f) f.FullPath.Contains("skip"))
        End Using
    End Sub

    <Fact>
    Public Sub DuplicatesWithoutSubfolders()
        Using d As New TestDir()
            d.File("x.txt", "same") : d.File("y.txt", "same") : d.File("sub/z.txt", "same")
            Dim all = Assert.Single(DuplicateCore.Find({d.Path}, New DuplicateOptions With {.MinBytes = 0}))
            Assert.Equal(3, all.Files.Count)
            Dim top = Assert.Single(DuplicateCore.Find({d.Path}, New DuplicateOptions With {.MinBytes = 0, .IncludeSubfolders = False}))
            Assert.Equal(2, top.Files.Count)
        End Using
    End Sub

    <Fact>
    Public Sub DuplicatesByNameOnly()
        Using d As New TestDir()
            d.File("a/Report.pdf", "one")
            d.File("b/report.PDF", "two two")
            d.File("c/other.pdf", "one")
            Dim g = Assert.Single(DuplicateCore.Find({d.Path}, New DuplicateOptions With {.SameName = True, .SameContent = False, .MinBytes = 0}))
            Assert.Equal(2, g.Files.Count)
            Assert.Equal(3, g.Wasted)                       ' all but the largest
            ' name + content: different content, so no group
            Assert.Empty(DuplicateCore.Find({d.Path}, New DuplicateOptions With {.SameName = True, .SameContent = True, .MinBytes = 0}))
        End Using
    End Sub

    <Fact>
    Public Sub DuplicatesBySizeAndTime()
        Using d As New TestDir()
            Dim a = d.File("a.bin", "1234") : Dim b = d.File("b.bin", "abcd") : Dim c = d.File("c.bin", "wxyz")
            Dim t As New DateTime(2024, 5, 1, 10, 0, 0)
            File.SetLastWriteTime(a, t) : File.SetLastWriteTime(b, t.AddSeconds(1)) : File.SetLastWriteTime(c, t.AddHours(1))
            Dim g = Assert.Single(DuplicateCore.Find({d.Path}, New DuplicateOptions With {.SameSize = True, .SameTime = True, .SameContent = False, .MinBytes = 0}))
            Assert.Equal(2, g.Files.Count)
        End Using
    End Sub

    <Fact>
    Public Sub ExtensionsAreParsed()
        Assert.Equal({"cbz", "mobi", "jpg"}, DuplicateCore.ParseExtensions("*.cbz; .MOBI, jpg *.* *"))
        Dim s As New AppSettings With {.DuplicateOnlyTypes = True, .DuplicateTypeGroups = New List(Of String) From {"Music"}, .DuplicateOtherTypes = "*.cbz"}
        Dim o = s.DuplicateOptions()
        Assert.Contains("mp3", o.Extensions)
        Assert.Contains("cbz", o.Extensions)
        Assert.DoesNotContain("jpg", o.Extensions)
    End Sub

    <Fact>
    Public Sub ToolsFolderIsNextToTheApp()
        Assert.Equal(Path.Combine(AppContext.BaseDirectory, "tools"), AppTools.ToolsFolder())
    End Sub
End Class
