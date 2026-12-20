Imports System.Collections.Generic
Imports Xunit

Public Class SimilarPicturesTests

    Private Shared Function Gray(seed As Integer, Optional noise As Integer = 0) As Byte(,)
        Dim r As New Random(seed)
        Dim g(7, 8) As Byte
        For y As Integer = 0 To 7
            For x As Integer = 0 To 8
                g(y, x) = CByte((x * 25 + y * 7 + r.Next(0, 3) * 0) Mod 256)
            Next
        Next
        ' a real "picture": a few bright and dark patches from the seed
        Dim pr As New Random(seed * 31 + 7)
        For k As Integer = 0 To 20
            Dim y = pr.Next(0, 8), x = pr.Next(0, 9)
            g(y, x) = CByte(pr.Next(0, 256))
        Next
        If noise > 0 Then
            Dim nr As New Random(seed + 1000)
            For y As Integer = 0 To 7
                For x As Integer = 0 To 8
                    g(y, x) = CByte(Math.Clamp(g(y, x) + nr.Next(-noise, noise + 1), 0, 255))
                Next
            Next
        End If
        Return g
    End Function

    Private Shared Function Print(g As Byte(,), w As Integer, h As Integer) As PicturePrint
        Dim sum As Integer = 0
        For Each v In g
            sum += v
        Next
        Return New PicturePrint With {.Hash = SimilarPictures.DHash(g), .Mean = sum \ 72, .Width = w, .Height = h}
    End Function

    <Fact>
    Public Sub RecompressedAndResizedCopiesAreGrouped()
        Dim original = Print(Gray(1), 4000, 3000)
        Dim smaller = Print(Gray(1), 1600, 1200)                 ' resized: same look, same shape
        Dim other = Print(Gray(2), 4000, 3000)                   ' another photo
        Dim tall = Print(Gray(1), 3000, 4000)                    ' other shape: not the same picture
        Dim items As New List(Of (File As FileEntry, Print As PicturePrint)) From {
            (New FileEntry With {.FullPath = "a.jpg", .Size = 5000000}, original),
            (New FileEntry With {.FullPath = "b.jpg", .Size = 400000}, smaller),
            (New FileEntry With {.FullPath = "c.jpg", .Size = 5000000}, other),
            (New FileEntry With {.FullPath = "d.jpg", .Size = 5000000}, tall)}
        Dim groups = SimilarPictures.Group(items, SimilarPictures.MaxDistance(1))
        Dim g = Assert.Single(groups)
        Assert.Equal(2, g.Files.Count)
        Assert.Equal("a.jpg", g.Files(0).FullPath)               ' most pixels first: the one to keep
        Assert.Equal(400000, g.Wasted)
    End Sub

    <Fact>
    Public Sub SmallChangesStayClose()
        Dim a = SimilarPictures.DHash(Gray(5))
        Dim b = SimilarPictures.DHash(Gray(5, 2))
        Assert.True(SimilarPictures.Distance(a, b) <= SimilarPictures.MaxDistance(1))
        Assert.True(SimilarPictures.Distance(a, SimilarPictures.DHash(Gray(6))) > SimilarPictures.MaxDistance(1))
    End Sub

    <Fact>
    Public Sub CacheRoundTrip()
        Using d As New TestDir()
            Dim f = IO.Path.Combine(d.Path, "c.txt")
            Dim cache As New Dictionary(Of String, PicturePrint)(StringComparer.OrdinalIgnoreCase)
            Dim fe As New FileEntry With {.FullPath = "C:\x.jpg", .Size = 10, .Modified = New Date(2026, 1, 1)}
            SimilarPictures.Remember(cache, fe, New PicturePrint With {.Hash = &HFEDCBA9876543210UL, .Mean = 99, .Width = 10, .Height = 20})
            SimilarPictures.SaveCache(f, cache)
            Dim back = SimilarPictures.Cached(SimilarPictures.LoadCache(f), fe)
            Assert.NotNull(back)
            Assert.Equal(&HFEDCBA9876543210UL, back.Hash)
            Assert.Equal(20, back.Height)
            Assert.Null(SimilarPictures.Cached(SimilarPictures.LoadCache(f), New FileEntry With {.FullPath = "C:\x.jpg", .Size = 11, .Modified = fe.Modified}))
        End Using
    End Sub
End Class
