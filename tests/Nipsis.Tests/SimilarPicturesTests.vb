Imports System.Collections.Generic
Imports System.IO
Imports System.IO.Compression
Imports System.Linq
Imports Xunit

''' <summary>
''' Data/pictures.txt.gz: 64×64 thumbnails of test photos (scikit-image samples, faces, two views of one scene) and of
''' copies of them: JPEG quality 15, a quarter of the size, turned 90° without a tag, brighter, more contrast, grey,
''' 3 % cropped and with a date stamp.
''' </summary>
Public Class SimilarPicturesTests

    Private Shared ReadOnly Pictures As Lazy(Of Dictionary(Of String, PicturePrint)) = New Lazy(Of Dictionary(Of String, PicturePrint))(AddressOf Load)

    Private Shared Function Load() As Dictionary(Of String, PicturePrint)
        Dim d As New Dictionary(Of String, PicturePrint)
        Dim file = Path.Combine(AppContext.BaseDirectory, "Data", "pictures.txt.gz")
        Using gz As New GZipStream(IO.File.OpenRead(file), CompressionMode.Decompress), r As New StreamReader(gz)
            Dim line As String = r.ReadLine()
            While line IsNot Nothing
                Dim p = line.Split(ControlChars.Tab)
                d(p(0)) = SimilarPictures.FromPixels(Convert.FromHexString(p(3)), Integer.Parse(p(1)), Integer.Parse(p(2)))
                line = r.ReadLine()
            End While
        End Using
        Return d
    End Function

    Private Shared Function Bases() As List(Of String)
        Return Pictures.Value.Keys.Where(Function(k) k.EndsWith("|orig")).Select(Function(k) k.Split("|"c)(0)).ToList()
    End Function

    <Theory>
    <InlineData(1, "jpeg15")>
    <InlineData(1, "small25")>
    <InlineData(1, "rot90")>
    <InlineData(1, "bright")>
    <InlineData(1, "contrast")>
    <InlineData(1, "stamp")>
    <InlineData(2, "gray")>
    <InlineData(0, "small25")>
    <InlineData(0, "rot90")>
    Public Sub CopiesAreFound(level As Integer, kind As String)
        Dim p = Pictures.Value
        Dim lim = SimilarPictures.LimitsFor(level)
        Dim missed As New List(Of String)
        For Each b In Bases()
            Dim v As PicturePrint = Nothing
            If Not p.TryGetValue(b & "|" & kind, v) Then Continue For
            If Not SimilarPictures.Alike(p(b & "|orig"), v, lim) Then missed.Add(b)
        Next
        Assert.Empty(missed)
    End Sub

    <Theory>
    <InlineData(0)>
    <InlineData(1)>
    <InlineData(2)>
    Public Sub DifferentPicturesAreNotMatched(level As Integer)
        Dim p = Pictures.Value
        Dim originals = p.Where(Function(kv) kv.Key.EndsWith("|orig")).ToList()
        Dim lim = SimilarPictures.LimitsFor(level)
        Dim wrong As New List(Of String)
        For i As Integer = 0 To originals.Count - 1
            For j As Integer = i + 1 To originals.Count - 1
                If SimilarPictures.Alike(originals(i).Value, originals(j).Value, lim) OrElse
                   SimilarPictures.Alike(originals(j).Value, originals(i).Value, lim) Then wrong.Add(originals(i).Key & " ~ " & originals(j).Key)
            Next
        Next
        Assert.Empty(wrong)
    End Sub

    <Fact>
    Public Sub GroupsHoldOnlyCopiesOfOnePicture()
        Dim p = Pictures.Value
        Dim items As New List(Of (File As FileEntry, Print As PicturePrint))
        For Each kv In p.Where(Function(x) Not x.Key.EndsWith("|crop3"))
            items.Add((New FileEntry With {.FullPath = kv.Key, .Size = 1000}, kv.Value))
        Next
        Dim groups = SimilarPictures.Group(items, 1)
        Assert.NotEmpty(groups)
        For Each g In groups
            Dim names = g.Files.Select(Function(f) f.FullPath.Split("|"c)(0)).Distinct().ToList()
            Assert.Single(names)
        Next
        ' the full-size original is the one to keep (most pixels)
        Dim astro = groups.First(Function(g) g.Files(0).FullPath.StartsWith("astronaut|"))
        Assert.DoesNotContain("small25", astro.Files(0).FullPath)
    End Sub

    <Fact>
    Public Sub TurningFourTimesGivesTheSamePicture()
        Dim a As Byte() = Enumerable.Range(0, 256).Select(Function(i) CByte(i)).ToArray()
        Assert.Equal(a, SimilarPictures.Rotate(SimilarPictures.Rotate(a, 16, 3), 16, 1))
        Assert.NotEqual(a, SimilarPictures.Rotate(a, 16, 1))
    End Sub

    <Fact>
    Public Sub FlatPicturesMatchOnlyTheSameColour()
        Dim white = Enumerable.Repeat(CByte(250), 256).ToArray()
        Dim black = Enumerable.Repeat(CByte(5), 256).ToArray()
        Assert.Equal(1.0, SimilarPictures.Correlation(white, white))
        Assert.Equal(0.0, SimilarPictures.Correlation(white, black))
    End Sub

    <Fact>
    Public Sub CacheRoundTrip()
        Using d As New TestDir()
            Dim f = Path.Combine(d.Path, SimilarPictures.CacheFileName)
            Dim cache As New Dictionary(Of String, PicturePrint)(StringComparer.OrdinalIgnoreCase)
            Dim fe As New FileEntry With {.FullPath = "C:\x.jpg", .Size = 10, .Modified = New Date(2026, 1, 1)}
            Dim pr = Pictures.Value("astronaut|orig")
            SimilarPictures.Remember(cache, fe, pr)
            SimilarPictures.SaveCache(f, cache)
            Dim back = SimilarPictures.Cached(SimilarPictures.LoadCache(f), fe)
            Assert.NotNull(back)
            Assert.Equal(pr.PHash, back.PHash)
            Assert.Equal(pr.Gray16, back.Gray16)
            Assert.Equal(pr.Color4, back.Color4)
            Assert.Equal(pr.Width, back.Width)
            Assert.Null(SimilarPictures.Cached(SimilarPictures.LoadCache(f), New FileEntry With {.FullPath = "C:\x.jpg", .Size = 11, .Modified = fe.Modified}))
        End Using
    End Sub
End Class
