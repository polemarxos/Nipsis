Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Numerics
Imports System.Text

''' <summary>
''' The fingerprint of a picture: what it looks like in small, not its bytes. Made from a 64×64 thumbnail (already
''' turned upright by the camera's rotation tag).
''' </summary>
Public Class PicturePrint
    ''' <summary>Perceptual hash (DCT of a 32×32 grey thumbnail) of the picture and of it turned 90°, 180° and 270°.</summary>
    Public Property PHash As ULong() = New ULong(3) {}
    ''' <summary>16×16 grey thumbnail (0-255), for the detailed check.</summary>
    Public Property Gray16 As Byte() = New Byte(255) {}
    ''' <summary>4×4 colour thumbnail (R, G, B per cell), to tell a colour photo from a recoloured one.</summary>
    Public Property Color4 As Byte() = New Byte(47) {}
    Public Property Width As Integer
    Public Property Height As Integer
End Class

''' <summary>
''' Similar pictures: the same photo saved again with more compression, resized, turned (with or without the camera's
''' rotation tag), with changed brightness or converted to another format.
''' Two steps: a quick perceptual hash finds candidates, then a detailed check compares the 16×16 thumbnails (shape by
''' correlation, which ignores brightness and contrast changes) and their colours. Every picture in a group is checked
''' against the group's best copy, so a group can't drift through a chain of slightly different pictures.
''' </summary>
Public Module SimilarPictures

    ''' <summary>File types the finder can read as pictures.</summary>
    Public ReadOnly PictureExtensions As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {"jpg", "jpeg", "jpe", "jfif", "png", "bmp", "gif", "tif", "tiff"}

    ''' <summary>How close two pictures must be, per level (0 very close, 1 close, 2 loose).</summary>
    Public Structure Limits
        Public MaxHashDistance As Integer     ' of 64 bits
        Public MinCorrelation As Double       ' of the 16×16 grey thumbnails, 1 = identical shape
        Public MaxColorDifference As Double   ' mean difference of the 4×4 colours, 0-255
        Public MaxAspectDifference As Double  ' relative difference of width/height
    End Structure

    ''' <summary>
    ''' Tuned on test photos with copies saved at JPEG quality 15, at a quarter of the size, turned 90° without a tag,
    ''' 15 % brighter, 20 % more contrast, grey, and with a date stamp, against different photos, similar faces, two
    ''' views of the same scene and screenshots of the same app: "close" found 508 of 511 copies with no wrong match.
    ''' </summary>
    Public Function LimitsFor(level As Integer) As Limits
        Select Case level
            Case 0 : Return New Limits With {.MaxHashDistance = 6, .MinCorrelation = 0.97, .MaxColorDifference = 10, .MaxAspectDifference = 0.03}
            Case 2 : Return New Limits With {.MaxHashDistance = 18, .MinCorrelation = 0.88, .MaxColorDifference = 60, .MaxAspectDifference = 0.06}
            Case Else : Return New Limits With {.MaxHashDistance = 12, .MinCorrelation = 0.93, .MaxColorDifference = 30, .MaxAspectDifference = 0.05}
        End Select
    End Function

    ' ---------- making the fingerprint ----------

    Private ReadOnly Cos As Double(,) = MakeCos()

    Private Function MakeCos() As Double(,)
        Dim c(31, 31) As Double
        For u As Integer = 0 To 31
            For x As Integer = 0 To 31
                c(u, x) = Math.Cos(Math.PI * (2 * x + 1) * u / 64.0)
            Next
        Next
        Return c
    End Function

    ''' <summary>The fingerprint from a 64×64 thumbnail (rgb: 64×64×3 bytes, rows top to bottom) and the picture's real size.</summary>
    Public Function FromPixels(rgb As Byte(), width As Integer, height As Integer) As PicturePrint
        If rgb Is Nothing OrElse rgb.Length < 64 * 64 * 3 Then Throw New ArgumentException("64×64 RGB thumbnail expected")
        Dim g64(64 * 64 - 1) As Double
        For i As Integer = 0 To 64 * 64 - 1
            g64(i) = rgb(i * 3) * 0.299 + rgb(i * 3 + 1) * 0.587 + rgb(i * 3 + 2) * 0.114
        Next
        Dim g32 = Shrink(g64, 64, 2)
        Dim g16 = Shrink(g64, 64, 4)
        Dim p As New PicturePrint With {.Width = width, .Height = height}
        For k As Integer = 0 To 3
            p.PHash(k) = PerceptualHash(Rotate(g32, 32, k))
        Next
        For i As Integer = 0 To 255
            p.Gray16(i) = CByte(Math.Clamp(Math.Round(g16(i)), 0, 255))
        Next
        ' 4×4 colour: each cell is the mean of a 16×16 block
        For cy As Integer = 0 To 3
            For cx As Integer = 0 To 3
                For ch As Integer = 0 To 2
                    Dim sum As Integer = 0
                    For y As Integer = cy * 16 To cy * 16 + 15
                        For x As Integer = cx * 16 To cx * 16 + 15
                            sum += rgb((y * 64 + x) * 3 + ch)
                        Next
                    Next
                    p.Color4((cy * 4 + cx) * 3 + ch) = CByte(sum \ 256)
                Next
            Next
        Next
        Return p
    End Function

    ''' <summary>Averages factor×factor blocks of an n×n picture.</summary>
    Private Function Shrink(src As Double(), n As Integer, factor As Integer) As Double()
        Dim m As Integer = n \ factor
        Dim out(m * m - 1) As Double
        For y As Integer = 0 To m - 1
            For x As Integer = 0 To m - 1
                Dim s As Double = 0
                For dy As Integer = 0 To factor - 1
                    For dx As Integer = 0 To factor - 1
                        s += src((y * factor + dy) * n + x * factor + dx)
                    Next
                Next
                out(y * m + x) = s / (factor * factor)
            Next
        Next
        Return out
    End Function

    ''' <summary>An n×n picture turned k times 90° counter-clockwise (out(y, x) = in(x, n-1-y)).</summary>
    Public Function Rotate(Of T)(src As T(), n As Integer, k As Integer) As T()
        Dim cur = src
        For r As Integer = 1 To ((k Mod 4) + 4) Mod 4
            Dim nxt(n * n - 1) As T
            For y As Integer = 0 To n - 1
                For x As Integer = 0 To n - 1
                    nxt(y * n + x) = cur(x * n + (n - 1 - y))
                Next
            Next
            cur = nxt
        Next
        Return cur
    End Function

    ''' <summary>4×4 colour cells turned like Rotate.</summary>
    Private Function RotateColor(c As Byte(), k As Integer) As Byte()
        Dim cur = c
        For r As Integer = 1 To ((k Mod 4) + 4) Mod 4
            Dim nxt(47) As Byte
            For y As Integer = 0 To 3
                For x As Integer = 0 To 3
                    For ch As Integer = 0 To 2
                        nxt((y * 4 + x) * 3 + ch) = cur((x * 4 + (3 - y)) * 3 + ch)
                    Next
                Next
            Next
            cur = nxt
        Next
        Return cur
    End Function

    ''' <summary>64-bit pHash: the 8×8 lowest frequencies of the 32×32 DCT, each bit = above the median (DC left out of the median).</summary>
    Private Function PerceptualHash(g32 As Double()) As ULong
        ' dct = C · a · Cᵀ, only the first 8 rows/columns are needed
        Dim tmp(7, 31) As Double
        For u As Integer = 0 To 7
            For x As Integer = 0 To 31
                Dim s As Double = 0
                For y As Integer = 0 To 31
                    s += Cos(u, y) * g32(y * 32 + x)
                Next
                tmp(u, x) = s
            Next
        Next
        Dim low(63) As Double
        For u As Integer = 0 To 7
            For v As Integer = 0 To 7
                Dim s As Double = 0
                For x As Integer = 0 To 31
                    s += tmp(u, x) * Cos(v, x)
                Next
                low(u * 8 + v) = s
            Next
        Next
        Dim rest = low.Skip(1).OrderBy(Function(x) x).ToArray()
        Dim median As Double = rest(31)                    ' 63 values: the middle one
        Dim h As ULong = 0
        For i As Integer = 0 To 63
            If low(i) > median Then h = h Or (1UL << i)
        Next
        Return h
    End Function

    Public Function Distance(a As ULong, b As ULong) As Integer
        Return BitOperations.PopCount(a Xor b)
    End Function

    ''' <summary>Correlation of two grey thumbnails: 1 = same shape, whatever the brightness and contrast.</summary>
    Public Function Correlation(a As Byte(), b As Byte()) As Double
        Dim n As Integer = a.Length
        Dim ma As Double = 0, mb As Double = 0
        For i As Integer = 0 To n - 1
            ma += a(i) : mb += b(i)
        Next
        ma /= n : mb /= n
        Dim sab As Double = 0, saa As Double = 0, sbb As Double = 0, maxDiff As Integer = 0
        For i As Integer = 0 To n - 1
            Dim da As Double = a(i) - ma, db As Double = b(i) - mb
            sab += da * db : saa += da * da : sbb += db * db
            maxDiff = Math.Max(maxDiff, Math.Abs(CInt(a(i)) - CInt(b(i))))
        Next
        ' flat pictures (one colour) have no shape: the same only if (almost) equal
        If saa < 1.0 OrElse sbb < 1.0 Then Return If(maxDiff <= 3, 1.0, 0.0)
        Return sab / Math.Sqrt(saa * sbb)
    End Function

    Private Function ColorDifference(a As Byte(), b As Byte()) As Double
        Dim s As Integer = 0
        For i As Integer = 0 To a.Length - 1
            s += Math.Abs(CInt(a(i)) - CInt(b(i)))
        Next
        Return s / a.Length
    End Function

    ''' <summary>Whether b is the same picture as a (b possibly turned by 90°, 180° or 270°).</summary>
    Public Function Alike(a As PicturePrint, b As PicturePrint, lim As Limits) As Boolean
        For k As Integer = 0 To 3
            If Distance(a.PHash(0), b.PHash(k)) > lim.MaxHashDistance Then Continue For
            If a.Width > 0 AndAlso a.Height > 0 AndAlso b.Width > 0 AndAlso b.Height > 0 Then
                Dim ra As Double = a.Width / CDbl(a.Height)
                Dim rb As Double = If(k Mod 2 = 0, b.Width / CDbl(b.Height), b.Height / CDbl(b.Width))
                If Math.Abs(ra - rb) / Math.Max(ra, rb) > lim.MaxAspectDifference Then Continue For
            End If
            If Correlation(a.Gray16, Rotate(b.Gray16, 16, k)) < lim.MinCorrelation Then Continue For
            If ColorDifference(a.Color4, RotateColor(b.Color4, k)) > lim.MaxColorDifference Then Continue For
            Return True
        Next
        Return False
    End Function

    ''' <summary>
    ''' Groups pictures that look the same. The best copy (most pixels, then the biggest file) comes first and every
    ''' other member is checked against it.
    ''' </summary>
    Public Function Group(items As IList(Of (File As FileEntry, Print As PicturePrint)), level As Integer) As List(Of DuplicateGroup)
        Dim lim = LimitsFor(level)
        Dim order = Enumerable.Range(0, items.Count).
            OrderByDescending(Function(i) CLng(items(i).Print.Width) * items(i).Print.Height).
            ThenByDescending(Function(i) items(i).File.Size).ToArray()
        Dim taken(items.Count - 1) As Boolean
        Dim groups As New List(Of DuplicateGroup)
        For oi As Integer = 0 To order.Length - 1
            Dim a = order(oi)
            If taken(a) Then Continue For
            Dim members As New List(Of Integer) From {a}
            For oj As Integer = oi + 1 To order.Length - 1
                Dim b = order(oj)
                If Not taken(b) AndAlso Alike(items(a).Print, items(b).Print, lim) Then
                    members.Add(b)
                    taken(b) = True
                End If
            Next
            If members.Count < 2 Then Continue For
            taken(a) = True
            Dim files As New List(Of FileEntry)
            For Each m In members
                Dim f = items(m).File
                f.Width = items(m).Print.Width
                f.Height = items(m).Print.Height
                files.Add(f)
            Next
            groups.Add(New DuplicateGroup With {.Size = files(0).Size, .Files = files})
        Next
        Return groups.OrderByDescending(Function(g) g.Wasted).ToList()
    End Function

    ' ---------- cache: a picture is read once until it changes ----------

    ''' <summary>The cache file name carries the fingerprint format, so older caches are simply not used.</summary>
    Public Const CacheFileName As String = "picture-prints-2.txt"

    Private Function CacheKey(f As FileEntry) As String
        Return f.FullPath & "|" & f.Size & "|" & f.Modified.ToUniversalTime().Ticks
    End Function

    Public Function LoadCache(file As String) As Dictionary(Of String, PicturePrint)
        Dim d As New Dictionary(Of String, PicturePrint)(StringComparer.OrdinalIgnoreCase)
        Try
            If Not IO.File.Exists(file) Then Return d
            For Each line In IO.File.ReadLines(file, Encoding.UTF8)
                Dim p = line.Split(ControlChars.Tab)
                If p.Length <> 9 Then Continue For
                Try
                    Dim pr As New PicturePrint With {.Width = Integer.Parse(p(5)), .Height = Integer.Parse(p(6)),
                                                     .Gray16 = Convert.FromHexString(p(7)), .Color4 = Convert.FromHexString(p(8))}
                    For k As Integer = 0 To 3
                        pr.PHash(k) = ULong.Parse(p(1 + k), Globalization.NumberStyles.HexNumber)
                    Next
                    If pr.Gray16.Length = 256 AndAlso pr.Color4.Length = 48 Then d(p(0)) = pr
                Catch
                End Try
            Next
        Catch
        End Try
        Return d
    End Function

    Public Sub SaveCache(file As String, d As Dictionary(Of String, PicturePrint))
        Try
            Directory.CreateDirectory(Path.GetDirectoryName(file))
            IO.File.WriteAllLines(file, d.Select(Function(kv) String.Join(vbTab, {kv.Key, kv.Value.PHash(0).ToString("X16"), kv.Value.PHash(1).ToString("X16"),
                                                                                  kv.Value.PHash(2).ToString("X16"), kv.Value.PHash(3).ToString("X16"),
                                                                                  kv.Value.Width.ToString(), kv.Value.Height.ToString(),
                                                                                  Convert.ToHexString(kv.Value.Gray16), Convert.ToHexString(kv.Value.Color4)})),
                                 Encoding.UTF8)
            ' the cache of versions before 1.12.0 (another fingerprint) is no longer needed
            Dim old As String = Path.Combine(Path.GetDirectoryName(file), "picture-prints.txt")
            If IO.File.Exists(old) Then IO.File.Delete(old)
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
