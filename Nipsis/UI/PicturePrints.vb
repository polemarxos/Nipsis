Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Drawing.Imaging
Imports System.IO

''' <summary>Reads a picture and makes its fingerprint (see SimilarPictures), turning it the way the camera's rotation tag says.</summary>
Public Module PicturePrints

    Private Const OrientationTag As Integer = &H112

    ''' <summary>The picture's fingerprint, or Nothing when it cannot be read as a picture.</summary>
    Public Function Make(file As String) As PicturePrint
        Try
            Using fs As New FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite Or FileShare.Delete, 1 << 16),
                  img = Image.FromStream(fs, False, False)
                Dim w As Integer = img.Width, h As Integer = img.Height
                If w < 16 OrElse h < 16 Then Return Nothing
                ' down to 64×64, turned the way the camera says; the matching itself is in SimilarPictures (tested)
                Using small As New Bitmap(64, 64, PixelFormat.Format24bppRgb)
                    Using g = Graphics.FromImage(small)
                        g.InterpolationMode = InterpolationMode.HighQualityBilinear
                        g.PixelOffsetMode = PixelOffsetMode.Half
                        g.CompositingQuality = CompositingQuality.HighQuality
                        ' transparent parts (png, gif) are seen on white, like in a viewer
                        g.Clear(Color.White)
                        Using ia As New ImageAttributes()
                            ia.SetWrapMode(WrapMode.TileFlipXY)              ' no dark edge from outside the picture
                            g.DrawImage(img, New Rectangle(0, 0, 64, 64), 0, 0, w, h, GraphicsUnit.Pixel, ia)
                        End Using
                    End Using
                    Dim turn = Rotation(img)
                    If turn <> RotateFlipType.RotateNoneFlipNone Then small.RotateFlip(turn)
                    If turn = RotateFlipType.Rotate90FlipNone OrElse turn = RotateFlipType.Rotate270FlipNone OrElse
                       turn = RotateFlipType.Rotate90FlipX OrElse turn = RotateFlipType.Rotate270FlipX Then
                        Dim t = w : w = h : h = t
                    End If
                    Dim rgb(64 * 64 * 3 - 1) As Byte
                    Dim data = small.LockBits(New Rectangle(0, 0, 64, 64), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb)
                    Try
                        Dim row(data.Stride - 1) As Byte
                        For y As Integer = 0 To 63
                            Runtime.InteropServices.Marshal.Copy(data.Scan0 + y * data.Stride, row, 0, data.Stride)
                            For x As Integer = 0 To 63
                                ' memory order is B, G, R
                                rgb((y * 64 + x) * 3) = row(x * 3 + 2)
                                rgb((y * 64 + x) * 3 + 1) = row(x * 3 + 1)
                                rgb((y * 64 + x) * 3 + 2) = row(x * 3)
                            Next
                        Next
                    Finally
                        small.UnlockBits(data)
                    End Try
                    Return SimilarPictures.FromPixels(rgb, w, h)
                End Using
            End Using
        Catch
            Return Nothing
        End Try
    End Function

    ''' <summary>The EXIF orientation (1-8) as the turn that shows the picture upright.</summary>
    Private Function Rotation(img As Image) As RotateFlipType
        Try
            If Array.IndexOf(img.PropertyIdList, OrientationTag) < 0 Then Return RotateFlipType.RotateNoneFlipNone
            Dim v As Integer = BitConverter.ToUInt16(img.GetPropertyItem(OrientationTag).Value, 0)
            Select Case v
                Case 2 : Return RotateFlipType.RotateNoneFlipX
                Case 3 : Return RotateFlipType.Rotate180FlipNone
                Case 4 : Return RotateFlipType.Rotate180FlipX
                Case 5 : Return RotateFlipType.Rotate90FlipX
                Case 6 : Return RotateFlipType.Rotate90FlipNone
                Case 7 : Return RotateFlipType.Rotate270FlipX
                Case 8 : Return RotateFlipType.Rotate270FlipNone
            End Select
        Catch
        End Try
        Return RotateFlipType.RotateNoneFlipNone
    End Function

    ''' <summary>A copy of a picture for the preview, upright and at most maxSide pixels, without keeping the file open.</summary>
    Public Function Preview(file As String, maxSide As Integer) As Bitmap
        Try
            Using fs As New FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite Or FileShare.Delete),
                  img = Image.FromStream(fs, False, False)
                Dim scale As Double = Math.Min(1.0, maxSide / CDbl(Math.Max(img.Width, img.Height)))
                Dim b As New Bitmap(Math.Max(1, CInt(img.Width * scale)), Math.Max(1, CInt(img.Height * scale)))
                Using g = Graphics.FromImage(b)
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic
                    g.DrawImage(img, New Rectangle(0, 0, b.Width, b.Height))
                End Using
                Dim turn = Rotation(img)
                If turn <> RotateFlipType.RotateNoneFlipNone Then b.RotateFlip(turn)
                Return b
            End Using
        Catch
            Return Nothing
        End Try
    End Function
End Module
