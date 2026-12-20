Imports System.IO
Imports Xunit

Public Class DupRealTests
    <Fact>
    Public Sub DefaultSettingsFindCopiesInGreekFolders()
        Using d As New TestDir()
            Dim data(300000) As Byte
            Call New Random(1).NextBytes(data)
            Directory.CreateDirectory(Path.Combine(d.Path, "ΕΙΚΟΝΕΣ", "ΔΙΚΕΣ ΜΟΥ"))
            Directory.CreateDirectory(Path.Combine(d.Path, "ΕΙΚΟΝΕΣ", "Άλλες"))
            File.WriteAllBytes(Path.Combine(d.Path, "ΕΙΚΟΝΕΣ", "ΔΙΚΕΣ ΜΟΥ", "IMG_1.JPG"), data)
            File.WriteAllBytes(Path.Combine(d.Path, "ΕΙΚΟΝΕΣ", "Άλλες", "copy.jpg"), data)
            Dim s As New AppSettings()
            s.Fix()
            Dim g = Assert.Single(DuplicateCore.Find({Path.Combine(d.Path, "ΕΙΚΟΝΕΣ")}, s.DuplicateOptions()))
            Assert.Equal(2, g.Files.Count)
            s.DuplicateOnlyTypes = True
            g = Assert.Single(DuplicateCore.Find({Path.Combine(d.Path, "ΕΙΚΟΝΕΣ")}, s.DuplicateOptions()))
            Assert.Equal(2, g.Files.Count)
        End Using
    End Sub
End Class
