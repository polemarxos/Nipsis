Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Runtime.InteropServices
Imports System.Windows.Forms
Imports Microsoft.Win32

Public Enum ButtonKind
    Primary
    Neutral
    Danger
End Enum

''' <summary>Light/dark colours, fonts and helpers that apply them to a whole control tree.</summary>
Public Module UiTheme

    <DllImport("uxtheme.dll", CharSet:=CharSet.Unicode)>
    Private Function SetWindowTheme(hWnd As IntPtr, pszSubAppName As String, pszSubIdList As String) As Integer
    End Function

    <DllImport("dwmapi.dll")>
    Private Function DwmSetWindowAttribute(hwnd As IntPtr, attr As Integer, ByRef value As Integer, size As Integer) As Integer
    End Function

    Public Property IsDark As Boolean

    ''' <summary>Picks light or dark from the setting (0 = follow Windows).</summary>
    Public Sub Init(setting As Integer)
        Select Case setting
            Case 1 : IsDark = False
            Case 2 : IsDark = True
            Case Else : IsDark = WindowsUsesDark()
        End Select
    End Sub

    Public Function WindowsUsesDark() As Boolean
        Try
            Using k = Registry.CurrentUser.OpenSubKey("Software\Microsoft\Windows\CurrentVersion\Themes\Personalize")
                Dim v = k?.GetValue("AppsUseLightTheme")
                Return v IsNot Nothing AndAlso CInt(v) = 0
            End Using
        Catch
            Return False
        End Try
    End Function

    Private Function Pick(light As Color, dark As Color) As Color
        Return If(IsDark, dark, light)
    End Function

    ' ---------- colours ----------
    Public ReadOnly Property Back As Color
        Get
            Return Pick(Color.FromArgb(246, 248, 250), Color.FromArgb(24, 26, 31))
        End Get
    End Property
    Public ReadOnly Property Surface As Color
        Get
            Return Pick(Color.White, Color.FromArgb(32, 35, 42))
        End Get
    End Property
    Public ReadOnly Property Sidebar As Color
        Get
            Return Pick(Color.FromArgb(236, 242, 246), Color.FromArgb(18, 20, 24))
        End Get
    End Property
    Public ReadOnly Property Text As Color
        Get
            Return Pick(Color.FromArgb(24, 32, 40), Color.FromArgb(232, 236, 240))
        End Get
    End Property
    Public ReadOnly Property SubText As Color
        Get
            Return Pick(Color.FromArgb(92, 104, 116), Color.FromArgb(150, 160, 172))
        End Get
    End Property
    Public ReadOnly Property Border As Color
        Get
            Return Pick(Color.FromArgb(218, 224, 230), Color.FromArgb(50, 54, 62))
        End Get
    End Property
    ''' <summary>The drop's cyan.</summary>
    Public ReadOnly Property Accent As Color
        Get
            Return Pick(Color.FromArgb(4, 132, 170), Color.FromArgb(34, 190, 220))
        End Get
    End Property
    Public ReadOnly Property AccentText As Color
        Get
            Return Pick(Color.White, Color.FromArgb(8, 24, 30))
        End Get
    End Property
    Public ReadOnly Property AccentSoft As Color
        Get
            Return Pick(Color.FromArgb(220, 242, 248), Color.FromArgb(22, 58, 68))
        End Get
    End Property
    Public ReadOnly Property Danger As Color
        Get
            Return Pick(Color.FromArgb(200, 40, 40), Color.FromArgb(232, 84, 84))
        End Get
    End Property
    Public ReadOnly Property Good As Color
        Get
            Return Pick(Color.FromArgb(22, 140, 70), Color.FromArgb(70, 200, 120))
        End Get
    End Property
    Public ReadOnly Property Warn As Color
        Get
            Return Pick(Color.FromArgb(176, 110, 0), Color.FromArgb(240, 180, 60))
        End Get
    End Property
    Public ReadOnly Property Hover As Color
        Get
            Return Pick(Color.FromArgb(222, 232, 238), Color.FromArgb(40, 44, 52))
        End Get
    End Property

    ' ---------- fonts ----------
    Public ReadOnly BodyFont As New Font("Segoe UI", 9.75F)
    Public ReadOnly SmallFont As New Font("Segoe UI", 8.75F)
    Public ReadOnly TitleFont As New Font("Segoe UI Semibold", 17.0F)
    Public ReadOnly SectionFont As New Font("Segoe UI Semibold", 10.5F)
    Public ReadOnly NavFont As New Font("Segoe UI", 10.25F)

    Private _iconFont As Font
    ''' <summary>Windows 11's icon font (Segoe Fluent Icons), or Windows 10's (Segoe MDL2 Assets).</summary>
    Public Function IconFont(size As Single) As Font
        If _iconFont Is Nothing Then
            Using test As New Font("Segoe Fluent Icons", 10.0F)
                _iconFont = If(test.Name = "Segoe Fluent Icons", New Font("Segoe Fluent Icons", 10.0F), New Font("Segoe MDL2 Assets", 10.0F))
            End Using
        End If
        Return New Font(_iconFont.FontFamily, size)
    End Function

    ' ---------- applying ----------

    ''' <summary>Dark title bar on Windows 10 2004+ / 11.</summary>
    Public Sub ApplyTitleBar(f As Form)
        Try
            Dim v As Integer = If(IsDark, 1, 0)
            DwmSetWindowAttribute(f.Handle, 20, v, 4)
        Catch
        End Try
    End Sub

    ''' <summary>Colours a control and everything inside it (custom controls paint themselves).</summary>
    Public Sub Apply(c As Control)
        Select Case True
            Case TypeOf c Is ListView
                Dim lv = DirectCast(c, ListView)
                lv.BackColor = Surface
                lv.ForeColor = Text
                lv.BorderStyle = BorderStyle.None
                ' dark scroll bars; the group titles are drawn by DoubleBufferedListView itself
                DarkScroll(lv)
            Case TypeOf c Is TreeView
                Dim tv = DirectCast(c, TreeView)
                tv.BackColor = Surface
                tv.ForeColor = Text
                tv.BorderStyle = BorderStyle.None
                tv.LineColor = SubText
                DarkScroll(tv)
            Case TypeOf c Is TextBox
                Dim tb = DirectCast(c, TextBox)
                tb.BackColor = Surface
                tb.ForeColor = Text
                tb.BorderStyle = BorderStyle.FixedSingle
                If tb.Multiline Then DarkScroll(tb)
            Case TypeOf c Is ComboBox
                Dim cb = DirectCast(c, ComboBox)
                cb.BackColor = Surface
                cb.ForeColor = Text
                cb.FlatStyle = FlatStyle.Flat
                DarkScroll(cb)
            Case TypeOf c Is ListBox
                c.BackColor = Surface
                c.ForeColor = Text
                DarkScroll(c)
            Case TypeOf c Is NumericUpDown
                c.BackColor = Surface
                c.ForeColor = Text
            Case TypeOf c Is CheckBox OrElse TypeOf c Is RadioButton
                c.ForeColor = Text
            Case TypeOf c Is ProgressBar
            Case TypeOf c Is FlatButton OrElse TypeOf c Is NavButton
                c.Invalidate()
            Case TypeOf c Is LinkLabel
                Dim ll = DirectCast(c, LinkLabel)
                ll.LinkColor = Accent
                ll.ActiveLinkColor = Accent
                ll.VisitedLinkColor = Accent
            Case TypeOf c Is Label
                If c.Tag Is Nothing Then c.ForeColor = Text
            Case TypeOf c Is SplitContainer
                c.BackColor = Border
            Case TypeOf c Is TabPage
                c.BackColor = Surface
                c.ForeColor = Text
        End Select
        For Each child As Control In c.Controls
            Apply(child)
        Next
    End Sub

    Private Sub DarkScroll(c As Control, Optional darkTheme As String = "DarkMode_Explorer")
        AddHandler c.HandleCreated, Sub(s, e) SetWindowTheme(c.Handle, If(IsDark, darkTheme, "Explorer"), Nothing)
        If c.IsHandleCreated Then SetWindowTheme(c.Handle, If(IsDark, darkTheme, "Explorer"), Nothing)
    End Sub

    ''' <summary>A label with a fixed role colour (Apply leaves it alone).</summary>
    ''' <summary>Right-click and drop-down menus in the theme's colours.</summary>
    Public Sub StyleMenu(m As ToolStripDropDown)
        If IsDark Then
            m.Renderer = New ToolStripProfessionalRenderer(New DarkMenuColors())
            m.ForeColor = Text
            m.BackColor = Surface
        End If
    End Sub

    Public Function MakeLabel(text As String, Optional sub_ As Boolean = False, Optional font As Font = Nothing) As Label
        Dim l As New Label With {.Text = text, .AutoSize = True, .Font = If(font, If(sub_, SmallFont, BodyFont)),
                                 .ForeColor = If(sub_, SubText, UiTheme.Text), .BackColor = Color.Transparent}
        If sub_ Then l.Tag = "sub"
        Return l
    End Function

    Public Function RoundedRect(r As RectangleF, radius As Single) As GraphicsPath
        Dim p As New GraphicsPath()
        Dim d As Single = radius * 2
        If d <= 0 Then
            p.AddRectangle(r)
            Return p
        End If
        p.AddArc(r.X, r.Y, d, d, 180, 90)
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90)
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90)
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90)
        p.CloseFigure()
        Return p
    End Function

    ''' <summary>The app icon at a given size (exact frame from app.ico when there is one).</summary>
    Public Function AppIcon(size As Integer) As Icon
        Try
            Using s = GetType(UiTheme).Assembly.GetManifestResourceStream("app.ico")
                If s IsNot Nothing Then Return New Icon(s, size, size)
            End Using
        Catch
        End Try
        Return SystemIcons.Application
    End Function
End Module

''' <summary>A flat button with rounded corners in the theme's colours.</summary>
Public Class FlatButton
    Inherits Control

    Public Property Kind As ButtonKind = ButtonKind.Neutral
    ''' <summary>Optional icon font glyph shown before the text.</summary>
    Public Property Glyph As String = ""
    Private _hover As Boolean
    Private _down As Boolean

    Public Sub New(text As String, Optional kind As ButtonKind = ButtonKind.Neutral, Optional glyph As String = "")
        SetStyle(ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or ControlStyles.UserPaint Or
                 ControlStyles.ResizeRedraw Or ControlStyles.SupportsTransparentBackColor, True)
        Me.Text = text
        Me.Kind = kind
        Me.Glyph = glyph
        Font = UiTheme.BodyFont
        Cursor = Cursors.Hand
        Height = 34
        BackColor = Color.Transparent
        AutoWidth()
    End Sub

    Public Sub AutoWidth()
        Dim w As Integer = TextRenderer.MeasureText(Text, Font).Width + 28
        If Glyph <> "" Then w += 24
        Width = Math.Max(84, w)
    End Sub

    Protected Overrides Sub OnTextChanged(e As EventArgs)
        MyBase.OnTextChanged(e)
        Invalidate()
    End Sub

    Protected Overrides Sub OnMouseEnter(e As EventArgs)
        _hover = True : Invalidate() : MyBase.OnMouseEnter(e)
    End Sub
    Protected Overrides Sub OnMouseLeave(e As EventArgs)
        _hover = False : _down = False : Invalidate() : MyBase.OnMouseLeave(e)
    End Sub
    Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
        _down = True : Invalidate() : MyBase.OnMouseDown(e)
    End Sub
    Protected Overrides Sub OnMouseUp(e As MouseEventArgs)
        _down = False : Invalidate() : MyBase.OnMouseUp(e)
    End Sub
    Protected Overrides Sub OnEnabledChanged(e As EventArgs)
        Invalidate() : MyBase.OnEnabledChanged(e)
    End Sub

    Protected Overrides Sub OnKeyDown(e As KeyEventArgs)
        MyBase.OnKeyDown(e)
        If e.KeyCode = Keys.Enter OrElse e.KeyCode = Keys.Space Then OnClick(EventArgs.Empty)
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g = e.Graphics
        g.SmoothingMode = SmoothingMode.AntiAlias
        Dim back As Color, fore As Color, border As Color
        Select Case Kind
            Case ButtonKind.Primary
                back = UiTheme.Accent : fore = UiTheme.AccentText : border = back
            Case ButtonKind.Danger
                back = UiTheme.Danger : fore = Color.White : border = back
            Case Else
                back = UiTheme.Surface : fore = UiTheme.Text : border = UiTheme.Border
        End Select
        If Not Enabled Then
            back = Color.FromArgb(If(UiTheme.IsDark, 110, 150), back)
            fore = Color.FromArgb(150, fore)
        ElseIf _down Then
            back = ControlPaint.Dark(back, 0.08F)
        ElseIf _hover Then
            back = If(Kind = ButtonKind.Neutral, UiTheme.Hover, ControlPaint.Light(back, 0.15F))
        End If
        Dim r As New RectangleF(0.5F, 0.5F, Width - 1.5F, Height - 1.5F)
        Using path = UiTheme.RoundedRect(r, 6), b As New SolidBrush(back), p As New Pen(border)
            g.FillPath(b, path)
            g.DrawPath(p, path)
        End Using
        Dim textRect As New Rectangle(0, 0, Width, Height)
        If Glyph <> "" Then
            Dim tw As Integer = TextRenderer.MeasureText(Text, Font).Width
            Dim total As Integer = tw + 22
            Dim x As Integer = (Width - total) \ 2
            Using f = UiTheme.IconFont(10.5F)
                TextRenderer.DrawText(g, Glyph, f, New Rectangle(x, 0, 18, Height), fore, TextFormatFlags.VerticalCenter Or TextFormatFlags.HorizontalCenter Or TextFormatFlags.NoPadding)
            End Using
            textRect = New Rectangle(x + 22, 0, tw + 4, Height)
            TextRenderer.DrawText(g, Text, Font, textRect, fore, TextFormatFlags.VerticalCenter Or TextFormatFlags.Left Or TextFormatFlags.NoPadding)
        Else
            TextRenderer.DrawText(g, Text, Font, textRect, fore, TextFormatFlags.VerticalCenter Or TextFormatFlags.HorizontalCenter)
        End If
        If Focused AndAlso ShowFocusCues Then
            Using p As New Pen(UiTheme.Accent, 1.5F) With {.DashStyle = DashStyle.Dot}
                g.DrawPath(p, UiTheme.RoundedRect(New RectangleF(2.5F, 2.5F, Width - 5.5F, Height - 5.5F), 5))
            End Using
        End If
    End Sub
End Class

''' <summary>A sidebar entry: icon glyph + text, highlighted when selected.</summary>
Public Class NavButton
    Inherits Control

    Public Property Glyph As String = ""
    ''' <summary>Background behind the button (empty = the sidebar colour).</summary>
    Public Property PaneColor As Color = Color.Empty
    Private _count As String = ""
    ''' <summary>A number shown on the right, e.g. how many programs a list holds.</summary>
    Public Property Count As String
        Get
            Return _count
        End Get
        Set(value As String)
            _count = If(value, "")
            Invalidate()
        End Set
    End Property
    Private _selected As Boolean
    Private _hover As Boolean

    Public Property Selected As Boolean
        Get
            Return _selected
        End Get
        Set(value As Boolean)
            _selected = value
            Invalidate()
        End Set
    End Property

    Public Sub New(text As String, glyph As String)
        SetStyle(ControlStyles.AllPaintingInWmPaint Or ControlStyles.OptimizedDoubleBuffer Or ControlStyles.UserPaint Or ControlStyles.ResizeRedraw, True)
        Me.Text = text
        Me.Glyph = glyph
        Height = 40
        Cursor = Cursors.Hand
        Font = UiTheme.NavFont
        TabStop = True
    End Sub

    Protected Overrides Sub OnMouseEnter(e As EventArgs)
        _hover = True : Invalidate() : MyBase.OnMouseEnter(e)
    End Sub
    Protected Overrides Sub OnMouseLeave(e As EventArgs)
        _hover = False : Invalidate() : MyBase.OnMouseLeave(e)
    End Sub
    Protected Overrides Sub OnKeyDown(e As KeyEventArgs)
        MyBase.OnKeyDown(e)
        If e.KeyCode = Keys.Enter OrElse e.KeyCode = Keys.Space Then OnClick(EventArgs.Empty)
    End Sub
    Protected Overrides Sub OnGotFocus(e As EventArgs)
        Invalidate() : MyBase.OnGotFocus(e)
    End Sub
    Protected Overrides Sub OnLostFocus(e As EventArgs)
        Invalidate() : MyBase.OnLostFocus(e)
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim g = e.Graphics
        g.SmoothingMode = SmoothingMode.AntiAlias
        g.Clear(If(PaneColor.IsEmpty, UiTheme.Sidebar, PaneColor))
        Dim r As New RectangleF(8, 2, Width - 16, Height - 4)
        If _selected OrElse _hover Then
            Using path = UiTheme.RoundedRect(r, 6), b As New SolidBrush(If(_selected, UiTheme.AccentSoft, UiTheme.Hover))
                g.FillPath(b, path)
            End Using
        End If
        If _selected Then
            Using b As New SolidBrush(UiTheme.Accent), path = UiTheme.RoundedRect(New RectangleF(8, 11, 3, Height - 22), 1.5F)
                g.FillPath(b, path)
            End Using
        End If
        Dim fore As Color = If(_selected, UiTheme.Accent, UiTheme.Text)
        Using f = UiTheme.IconFont(12.0F)
            TextRenderer.DrawText(g, Glyph, f, New Rectangle(20, 0, 24, Height), fore, TextFormatFlags.VerticalCenter Or TextFormatFlags.HorizontalCenter Or TextFormatFlags.NoPadding)
        End Using
        Dim countW As Integer = 0
        If _count <> "" Then
            countW = TextRenderer.MeasureText(g, _count, UiTheme.SmallFont).Width + 6
            TextRenderer.DrawText(g, _count, UiTheme.SmallFont, New Rectangle(Width - 14 - countW, 0, countW, Height), UiTheme.SubText,
                                  TextFormatFlags.VerticalCenter Or TextFormatFlags.Right)
        End If
        TextRenderer.DrawText(g, Text, Font, New Rectangle(52, 0, Math.Max(0, Width - 58 - countW - 8), Height), fore, TextFormatFlags.VerticalCenter Or TextFormatFlags.Left Or TextFormatFlags.EndEllipsis)
        If Focused AndAlso ShowFocusCues Then
            Using p As New Pen(UiTheme.Accent) With {.DashStyle = DashStyle.Dot}
                g.DrawPath(p, UiTheme.RoundedRect(r, 6))
            End Using
        End If
    End Sub
End Class

''' <summary>Menu colours for the dark theme.</summary>
Public Class DarkMenuColors
    Inherits ProfessionalColorTable
    Public Overrides ReadOnly Property ToolStripDropDownBackground As Color
        Get
            Return UiTheme.Surface
        End Get
    End Property
    Public Overrides ReadOnly Property ImageMarginGradientBegin As Color
        Get
            Return UiTheme.Surface
        End Get
    End Property
    Public Overrides ReadOnly Property ImageMarginGradientMiddle As Color
        Get
            Return UiTheme.Surface
        End Get
    End Property
    Public Overrides ReadOnly Property ImageMarginGradientEnd As Color
        Get
            Return UiTheme.Surface
        End Get
    End Property
    Public Overrides ReadOnly Property MenuItemSelected As Color
        Get
            Return UiTheme.AccentSoft
        End Get
    End Property
    Public Overrides ReadOnly Property MenuItemBorder As Color
        Get
            Return UiTheme.Accent
        End Get
    End Property
    Public Overrides ReadOnly Property MenuBorder As Color
        Get
            Return UiTheme.Border
        End Get
    End Property
End Class
