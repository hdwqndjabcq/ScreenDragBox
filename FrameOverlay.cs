using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal sealed class FrameOverlay : IDisposable
{
    private const int CornerRadius = 11;
    private readonly BorderTile[] tiles = new BorderTile[4];
    private readonly Rectangle[] tileBounds = new Rectangle[4];
    private Rectangle drawnBounds;
    private Color drawnStart;
    private Color drawnEnd;
    private int drawnBorderWidth;

    public FrameOverlay()
    {
        try
        {
            for (int index = 0; index < tiles.Length; index++)
                tiles[index] = new BorderTile();
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void Draw(Rectangle bounds, Color start, Color end, byte opacity, int borderWidth)
    {
        Rectangle footprint = PadThinFrame(bounds, borderWidth);
        bool redraw = drawnBounds.Size != footprint.Size || drawnStart != start || drawnEnd != end || drawnBorderWidth != borderWidth;
        if (redraw)
        {
            LayoutTiles(footprint.Size, borderWidth);
            using (var outline = CreateOutline(footprint.Size, borderWidth))
            using (var gradient = new LinearGradientBrush(PointF.Empty,
                new PointF(footprint.Width, footprint.Height), start, end))
            {
                for (int index = 0; index < tiles.Length; index++)
                    tiles[index].Paint(tileBounds[index], outline, gradient);
            }
        }

        for (int index = 0; index < tiles.Length; index++)
        {
            Rectangle tile = tileBounds[index];
            tile.Offset(footprint.Location);
            tiles[index].Present(tile, opacity, redraw);
        }

        drawnBounds = footprint;
        drawnStart = start;
        drawnEnd = end;
        drawnBorderWidth = borderWidth;
    }

    private static Rectangle PadThinFrame(Rectangle bounds, int borderWidth)
    {
        int extraWidth = Math.Max(0, borderWidth - bounds.Width);
        int extraHeight = Math.Max(0, borderWidth - bounds.Height);
        return new Rectangle(bounds.X - extraWidth / 2, bounds.Y - extraHeight / 2,
            bounds.Width + extraWidth, bounds.Height + extraHeight);
    }

    private void LayoutTiles(Size size, int borderWidth)
    {
        // Keep only pixels near the outline, even when the selection spans multiple monitors.
        int cornerBand = Math.Max(CornerRadius, borderWidth) + 1;
        int top = Math.Min(cornerBand, (size.Height + 1) / 2);
        int bottom = Math.Min(cornerBand, size.Height - top);
        int middle = size.Height - top - bottom;
        int left = Math.Min(borderWidth + 1, (size.Width + 1) / 2);
        int right = Math.Min(borderWidth + 1, size.Width - left);
        tileBounds[0] = new Rectangle(0, 0, size.Width, top);
        tileBounds[1] = new Rectangle(0, size.Height - bottom, size.Width, bottom);
        tileBounds[2] = new Rectangle(0, top, left, middle);
        tileBounds[3] = new Rectangle(size.Width - right, top, right, middle);
    }

    internal static GraphicsPath CreateOutline(Size size, int borderWidth)
    {
        var path = new GraphicsPath(FillMode.Alternate);
        var outer = new RectangleF(0, 0, size.Width, size.Height);
        AddRoundedRectangle(path, outer, CornerRadius);
        int shortestSide = Math.Min(size.Width, size.Height);
        float stroke = shortestSide <= borderWidth ? borderWidth :
            Math.Min(borderWidth, Math.Max(1, (shortestSide - 4) / 2f));
        outer.Inflate(-stroke, -stroke);
        if (outer.Width > 0 && outer.Height > 0)
            AddRoundedRectangle(path, outer, Math.Max(0, CornerRadius - stroke));
        return path;
    }

    private static void AddRoundedRectangle(GraphicsPath path, RectangleF bounds, float radius)
    {
        float diameter = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
        if (diameter == 0)
        {
            path.AddRectangle(bounds);
            return;
        }
        path.StartFigure();
        path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
    }

    public void Hide()
    {
        foreach (BorderTile tile in tiles)
            tile.Hide();
    }

    public void Dispose()
    {
        foreach (BorderTile tile in tiles)
        {
            if (tile != null)
                tile.Dispose();
        }
    }

    private sealed class BorderTile : NativeWindow, IDisposable
    {
        private const int Popup = unchecked((int)0x80000000);
        private const int Topmost = 0x00000008;
        private const int Transparent = 0x00000020;
        private const int ToolWindow = 0x00000080;
        private const int Layered = 0x00080000;
        private const int NoActivate = 0x08000000;
        private const uint ShowTopmost = 0x0053; // Show without resizing, moving or activating.
        private const uint UseAlpha = 2;

        private readonly IntPtr dc;
        private IntPtr nativeBitmap;
        private IntPtr previousBitmap;
        private Bitmap pixels;
        private Graphics surface;
        private Rectangle lastBounds;
        private byte lastOpacity;
        private bool visible;

        public BorderTile()
        {
            dc = CreateCompatibleDC(IntPtr.Zero);
            if (dc == IntPtr.Zero)
                throw new Win32Exception(Marshal.GetLastWin32Error());

            try
            {
                CreateHandle(new CreateParams
                {
                    Caption = "ScreenDragBox Border",
                    Style = Popup,
                    ExStyle = Topmost | Transparent | ToolWindow | Layered | NoActivate
                });
            }
            catch
            {
                DeleteDC(dc);
                throw;
            }
        }

        public void Paint(Rectangle tile, GraphicsPath outline, Brush gradient)
        {
            if (tile.Width == 0 || tile.Height == 0)
                return;

            EnsureCapacity(tile.Size);
            surface.ResetTransform();
            var activeArea = new Rectangle(Point.Empty, tile.Size);
            surface.SetClip(activeArea);
            surface.CompositingMode = CompositingMode.SourceCopy;
            surface.FillRectangle(Brushes.Transparent, activeArea);
            surface.CompositingMode = CompositingMode.SourceOver;
            surface.TranslateTransform(-tile.X, -tile.Y);
            surface.FillPath(gradient, outline);
        }

        private void EnsureCapacity(Size size)
        {
            if (pixels != null && pixels.Width >= size.Width && pixels.Height >= size.Height)
                return;

            int width = GrowCapacity(size.Width, pixels == null ? 0 : pixels.Width);
            int height = GrowCapacity(size.Height, pixels == null ? 0 : pixels.Height);

            ReleaseBitmap();
            var header = new BitmapHeader
            {
                Size = (uint)Marshal.SizeOf(typeof(BitmapHeader)), Width = width, Height = -height,
                Planes = 1, BitsPerPixel = 32
            };
            IntPtr data;
            nativeBitmap = CreateDIBSection(dc, ref header, 0, out data, IntPtr.Zero, 0);
            if (nativeBitmap == IntPtr.Zero)
                throw new Win32Exception(Marshal.GetLastWin32Error());

            previousBitmap = SelectObject(dc, nativeBitmap);
            pixels = new Bitmap(width, height, width * 4, PixelFormat.Format32bppPArgb, data);
            surface = Graphics.FromImage(pixels);
            surface.SmoothingMode = SmoothingMode.AntiAlias;
            surface.PixelOffsetMode = PixelOffsetMode.Half;
        }

        private static int GrowCapacity(int required, int current)
        {
            if (required <= current)
                return current;

            // Grow in larger steps so a continuous drag rarely recreates its backing surface.
            return (Math.Max(required, current + current / 2) + 15) / 16 * 16;
        }

        public void Present(Rectangle bounds, byte opacity, bool redrawn)
        {
            if (bounds.Width == 0 || bounds.Height == 0)
            {
                Hide();
                return;
            }
            if (visible && !redrawn && bounds == lastBounds && opacity == lastOpacity)
                return;

            Point position = bounds.Location;
            Size dimensions = bounds.Size;
            Point source = Point.Empty;
            var blend = new Blend { Opacity = opacity, AlphaFormat = 1 };
            if (!UpdateLayeredWindow(Handle, IntPtr.Zero, ref position, ref dimensions, dc,
                ref source, 0, ref blend, UseAlpha))
                return;

            if (!visible)
                visible = SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, ShowTopmost);
            lastBounds = bounds;
            lastOpacity = opacity;
        }

        public void Hide()
        {
            if (!visible)
                return;
            ShowWindow(Handle, 0);
            visible = false;
        }

        private void ReleaseBitmap()
        {
            if (surface != null)
            {
                surface.Dispose();
                surface = null;
            }
            if (pixels != null)
            {
                pixels.Dispose();
                pixels = null;
            }
            if (nativeBitmap == IntPtr.Zero)
                return;
            SelectObject(dc, previousBitmap);
            DeleteObject(nativeBitmap);
            nativeBitmap = IntPtr.Zero;
        }

        public void Dispose()
        {
            DestroyHandle();
            ReleaseBitmap();
            DeleteDC(dc);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapHeader
    {
        public uint Size;
        public int Width, Height;
        public ushort Planes, BitsPerPixel;
        public uint Compression, ImageSize;
        public int HorizontalResolution, VerticalResolution;
        public uint Colors, ImportantColors;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Blend
    {
        public byte Operation, Flags, Opacity, AlphaFormat;
    }

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern IntPtr CreateCompatibleDC(IntPtr device);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern IntPtr CreateDIBSection(IntPtr device, ref BitmapHeader info,
        uint usage, out IntPtr pixels, IntPtr section, uint offset);

    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr dc, IntPtr handle);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr handle);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr dc);

    [DllImport("user32.dll")]
    private static extern bool UpdateLayeredWindow(IntPtr window, IntPtr destination, ref Point position,
        ref Size size, IntPtr source, ref Point origin, uint key, ref Blend blend, uint flags);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr window, int command);
}
