Imports System.Drawing
Imports System.Windows.Forms

''' <summary>
''' Lays out a small dialog as one column (content, error line, buttons) and sizes the window to fit it, also after
''' a DPI change or when the error line appears. (A form's own AutoSize ignores docked controls, which left these
''' dialogs squeezed to a narrow strip.)
''' </summary>
Public Module DialogLayout

    ''' <summary>
    ''' Sizes are written for 100 % scaling; on a screen set to 125 % or more the dialog's controls are scaled up
    ''' to match its text (call from OnLoad, before the base).
    ''' </summary>
    Public Sub ScaleForDpi(f As Form)
        Dim factor As Single = f.DeviceDpi / 96.0F
        If Math.Abs(factor - 1.0F) > 0.01F Then f.Scale(New SizeF(factor, factor))
    End Sub

    Public Sub Arrange(f As Form, ParamArray parts As Control())
        f.AutoSize = False
        f.Padding = Padding.Empty
        Dim root As New TableLayoutPanel With {.ColumnCount = 1, .AutoSize = True, .AutoSizeMode = AutoSizeMode.GrowAndShrink,
                                               .Location = New Point(18, 18), .BackColor = Color.Transparent}
        root.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        For Each p In parts
            p.Dock = DockStyle.None
            p.Anchor = If(TypeOf p Is FlowLayoutPanel AndAlso DirectCast(p, FlowLayoutPanel).FlowDirection = FlowDirection.RightToLeft,
                          AnchorStyles.Top Or AnchorStyles.Right, AnchorStyles.Top Or AnchorStyles.Left)
            root.RowCount += 1
            root.RowStyles.Add(New RowStyle(SizeType.AutoSize))
            root.Controls.Add(p, 0, root.RowCount - 1)
        Next
        f.Controls.Add(root)
        Dim fit = Sub()
                      Dim pad As Integer = root.Left
                      f.ClientSize = New Size(root.PreferredSize.Width + pad * 2, root.PreferredSize.Height + pad * 2)
                  End Sub
        AddHandler root.SizeChanged, Sub() fit()
        AddHandler f.Load, Sub() fit()
    End Sub
End Module
