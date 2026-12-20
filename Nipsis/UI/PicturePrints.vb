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
                If w < 8 OrElse h < 8 Then Return Nothing
                ' 1. down to 64×64 (fast enough on big photos), 2. turn as the camera says, 3. down to 9×8 grey
                Using small As New Bitmap(64, 64, PixelFormat.Format24bppRgb)
                    Using g = Graphics.FromImage(small)
                        g.InterpolationMode = InterpolationMode.HighQualityBilinear
                        g.PixelOffsetMode = PixelOffsetMode.Half
                        g.DrawImage(img, New Rectangle(0, 0, 64, 64))
                    End Using
                    Dim turn = Rotation(img)
                    If turn <> RotateFlipType.RotateNoneFlipNone Then small.RotateFlip(turn)
                    If turn = RotateFlipType.Rotate90FlipNone OrElse turn = RotateFlipType.Rotate270FlipNone OrElse
                       turn = RotateFlipType.Rotate90FlipX OrElse turn = RotateFlipType.Rotate270FlipX Then
                        Dim t = w : w = h : h = t
                    End If
                    Using tiny As New Bitmap(9, 8, PixelFormat.Format24bppRgb)
                        Using g = Graphics.FromImage(tiny)
                            g.InterpolationMode = InterpolationMode.HighQualityBilinear
                            g.PixelOffsetMode = PixelOffsetMode.Half
                            g.DrawImage(small, New Rectangle(0, 0, 9, 8))
                        End Using
                        Dim gray(7, 8) As Byte
                        Dim sum As Integer = 0
                        For y As Integer = 0 To 7
                            For x As Integer = 0 To 8
                                Dim c = tiny.GetPixel(x, y)
                                Dim v As Integer = (c.R * 299 + c.G * 587 + c.B * 114) \ 1000
                                gray(y, x) = CByte(v)
                                sum += v
                            Next
                        Next
                        Return New PicturePrint With {.Hash = SimilarPictures.DHash(gray), .Mean = sum \ 72, .Width = w, .Height = h}
                    End Using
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
