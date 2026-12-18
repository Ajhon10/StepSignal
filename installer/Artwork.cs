using System.Drawing;
using System.Drawing.Imaging;

internal static class Artwork
{
    static void Mark(Graphics g, Brush gold, float x, float y, float size)
    {
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.TranslateTransform(x, y);
        g.ScaleTransform(size / 60, size / 60);
        g.FillPolygon(gold, new[] { new Point(10,0), new Point(60,0), new Point(60,50),
            new Point(50,60), new Point(0,60), new Point(0,10) });
        int[] heights = { 14,30,44,24,12 };
        for (int i = 0; i < heights.Length; i++)
            g.FillRectangle(Brushes.Black, 9 + i * 9, 30 - heights[i] / 2, 6, heights[i]);
        g.ResetTransform();
    }

    static void Main()
    {
        using (var amber = new SolidBrush(Color.FromArgb(255,184,32)))
        using (var steel = new SolidBrush(Color.FromArgb(23,27,29)))
        using (var banner = new Bitmap(493, 58, PixelFormat.Format24bppRgb))
        using (var dialog = new Bitmap(493, 312, PixelFormat.Format24bppRgb))
        {
            using (var g = Graphics.FromImage(banner))
            {
                g.Clear(Color.White);
                g.FillRectangle(amber, 0,55,493,3);
                Mark(g, amber, 436,7,42);
            }
            using (var g = Graphics.FromImage(dialog))
            using (var font = new Font("Impact",25,FontStyle.Regular, GraphicsUnit.Pixel))
            using (var format = new StringFormat { Alignment = StringAlignment.Center })
            {
                g.Clear(Color.White);
                g.FillRectangle(steel, 0,0,164,312);
                g.FillRectangle(amber, 164,0,3,312);
                Mark(g, amber, 40,80,84);
                g.DrawString("STEPSIGNAL",font,Brushes.White,new PointF(82,174),format);
            }
            banner.Save(@"obj\installer\banner.bmp", ImageFormat.Bmp);
            dialog.Save(@"obj\installer\dialog.bmp", ImageFormat.Bmp);
        }
    }
}
