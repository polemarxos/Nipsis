Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Numerics
Imports System.Text

''' <summary>The fingerprint of a picture: what it looks like in small, not its bytes.</summary>
Public Class PicturePrint
    ''' <summary>64-bit difference hash of a 9×8 grey thumbnail: bit set when a pixel is brighter than the one on its right.</summary>
    Public Property Hash As ULong
    ''' <summary>Average brightness 0-255 (so a dark and a light flat picture are not "the same").</summary>
    Public Property Mean As Integer
    Public Property Width As Integer
    Public Property Height As Integer
End Class

''' <summary>
''' Similar pictures: the same photo saved again with more compression, resized, rotated by the camera tag or
''' converted to another format. Each picture is reduced to a 9×8 grey thumbnail and compared by shape, not bytes.
''' </summary>
Public Module SimilarPictures

    ''' <summary>File types the finder can read as pictures.</summary>
    Public ReadOnly PictureExtensions As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {"jpg", "jpeg", "jpe", "jfif", "png", "bmp", "gif", "tif", "tiff"}

    ''' <summary>How many of the 64 bits may differ, by level: 0 very close, 1 close, 2 loose.</summary>
    Public Function MaxDistance(level As Integer) As Integer
        Select Case level
            Case 0 : Return 3
            Case 2 : Return 10
            Case Else : Return 6
        End Select
    End Function

    ''' <summary>The difference hash of a 9 wide × 8 high grey picture (values 0-255, gray(y, x)).</summary>
    Public Function DHash(gray As Byte(,)) As ULong
        Dim h As ULong = 0
        Dim bit As Integer = 0
        For y As Integer = 0 To 7
            For x As Integer = 0 To 7
                If gray(y, x) > gray(y, x + 1) Then h = h Or (1UL << bit)
                bit += 1
            Next
        Next
        Return h
    End Function

    Public Function Distance(a As ULong, b As ULong) As Integer
        Return BitOperations.PopCount(a Xor b)
    End Function

    ''' <summary>Same picture: close fingerprint, similar brightness and the same shape (a crop or another photo of a different shape is not).</summary>
    Public Function Alike(a As PicturePrint, b As PicturePrint, maxDist As Integer) As Boolean
        If Distance(a.Hash, b.Hash) > maxDist Then Return False
        If Math.Abs(a.Mean - b.Mean) > 24 Then Return False
        If a.Width > 0 AndAlso a.Height > 0 AndAlso b.Width > 0 AndAlso b.Height > 0 Then
            Dim ra As Double = a.Width / CDbl(a.Height), rb As Double = b.Width / CDbl(b.Height)
            If Math.Abs(ra - rb) / Math.Max(ra, rb) > 0.04 Then Return False
        End If
        Return True
    End Function

    ''' <summary>
    ''' Groups pictures that look the same. Pictures are joined when alike to any member, so a group can hold a chain of
    ''' close versions. The best copy (most pixels, then the biggest file) comes first: it is the one to keep.
    ''' </summary>
    Public Function Group(items As IList(Of (File As FileEntry, Print As PicturePrint)), maxDist As Integer) As List(Of DuplicateGroup)
        Dim n As Integer = items.Count
        Dim parent(n - 1) As Integer
        For i As Integer = 0 To n - 1
            parent(i) = i
        Next
        Dim find As Func(Of Integer, Integer) = Nothing
        find = Function(i)
                   While parent(i) <> i
                       parent(i) = parent(parent(i))
                       i = parent(i)
                   End While
                   Return i
               End Function
        For i As Integer = 0 To n - 1
            For j As Integer = i + 1 To n - 1
                If Alike(items(i).Print, items(j).Print, maxDist) Then
                    Dim a = find(i), b = find(j)
                    If a <> b Then parent(b) = a
                End If
            Next
        Next
        Dim byRoot As New Dictionary(Of Integer, List(Of FileEntry))
        For i As Integer = 0 To n - 1
            Dim r = find(i)
            Dim l As List(Of FileEntry) = Nothing
            If Not byRoot.TryGetValue(r, l) Then
                l = New List(Of FileEntry)
                byRoot(r) = l
            End If
            Dim f = items(i).File
            f.Width = items(i).Print.Width
            f.Height = items(i).Print.Height
            l.Add(f)
        Next
        Dim groups As New List(Of DuplicateGroup)
        For Each l In byRoot.Values.Where(Function(x) x.Count > 1)
            Dim sorted = l.OrderByDescending(Function(f) CLng(f.Width) * f.Height).ThenByDescending(Function(f) f.Size).ToList()
            groups.Add(New DuplicateGroup With {.Size = sorted(0).Size, .Files = sorted})
        Next
        Return groups.OrderByDescending(Function(g) g.Wasted).ToList()
    End Function

    ' ---------- cache: a picture is read once until it changes ----------

    Private Function CacheKey(f As FileEntry) As String
        Return f.FullPath & "|" & f.Size & "|" & f.Modified.ToUniversalTime().Ticks
    End Function

    Public Function LoadCache(file As String) As Dictionary(Of String, PicturePrint)
        Dim d As New Dictionary(Of String, PicturePrint)(StringComparer.OrdinalIgnoreCase)
        Try
            If Not IO.File.Exists(file) Then Return d
            For Each line In IO.File.ReadLines(file, Encoding.UTF8)
                Dim p = line.Split(ControlChars.Tab)
                If p.Length <> 5 Then Continue For
                Dim h As ULong, m, w, hh As Integer
                If ULong.TryParse(p(1), Globalization.NumberStyles.HexNumber, Nothing, h) AndAlso Integer.TryParse(p(2), m) AndAlso
                   Integer.TryParse(p(3), w) AndAlso Integer.TryParse(p(4), hh) Then
                    d(p(0)) = New PicturePrint With {.Hash = h, .Mean = m, .Width = w, .Height = hh}
                End If
            Next
        Catch
        End Try
        Return d
    End Function

    Public Sub SaveCache(file As String, d As Dictionary(Of String, PicturePrint))
        Try
            Directory.CreateDirectory(Path.GetDirectoryName(file))
            IO.File.WriteAllLines(file, d.Select(Function(kv) kv.Key & vbTab & kv.Value.Hash.ToString("X16") & vbTab & kv.Value.Mean & vbTab &
                                                              kv.Value.Width & vbTab & kv.Value.Height), Encoding.UTF8)
        Catch ex As Exception
            Log.Write("Could not save the picture cache", ex)
        End Try
    End Sub

    Public Function Cached(d As Dictionary(Of String, PicturePrint), f As FileEntry) As PicturePrint
        Dim p As PicturePrint = Nothing
        Return If(d.TryGetValue(CacheKey(f), p), p, Nothing)
    End Function

    Public Sub Remember(d As Dictionary(Of String, PicturePrint), f As FileEntry, p As PicturePrint)
        SyncLock d
            d(CacheKey(f)) = p
        End SyncLock
    End Sub
End Module
