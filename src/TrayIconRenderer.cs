using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace HwCharge
{
    internal static class TrayIconRenderer
    {
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        public static Icon CreateBadgeIcon(int upperPercent, bool hasError)
        {
            Size iconSize = SystemInformation.SmallIconSize;
            int size = Math.Max(16, Math.Min(64, Math.Max(iconSize.Width, iconSize.Height)));

            Color bgColor;
            string label;

            if (hasError || upperPercent < 0)
            {
                bgColor = Color.FromArgb(220, 38, 38);
                label = "!";
            }
            else
            {
                label = upperPercent.ToString();
                if (upperPercent <= 80)
                {
                    bgColor = Color.FromArgb(22, 163, 74);
                }
                else if (upperPercent <= 95)
                {
                    bgColor = Color.FromArgb(217, 119, 6);
                }
                else
                {
                    bgColor = Color.FromArgb(37, 99, 235);
                }
            }

            using (Bitmap bmp = new Bitmap(size, size))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                g.Clear(Color.Transparent);

                int radius = Math.Max(3, size / 5);
                Rectangle rect = new Rectangle(0, 0, size - 1, size - 1);
                using (GraphicsPath path = CreateRoundedRect(rect, radius))
                using (SolidBrush fill = new SolidBrush(bgColor))
                {
                    g.FillPath(fill, path);
                }

                float fontSize;
                if (label.Length >= 3)
                {
                    fontSize = size * 0.42f;
                }
                else
                {
                    fontSize = size * 0.54f;
                }

                using (Font font = new Font("Segoe UI", fontSize, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush textBrush = new SolidBrush(Color.White))
                using (StringFormat fmt = new StringFormat())
                {
                    fmt.Alignment = StringAlignment.Center;
                    fmt.LineAlignment = StringAlignment.Center;
                    fmt.FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip;
                    RectangleF textRect = new RectangleF(-1f, 0.5f, size + 2f, size);
                    g.DrawString(label, font, textBrush, textRect, fmt);
                }

                IntPtr hIcon = bmp.GetHicon();
                try
                {
                    using (Icon temp = Icon.FromHandle(hIcon))
                    {
                        return (Icon)temp.Clone();
                    }
                }
                finally
                {
                    DestroyIcon(hIcon);
                }
            }
        }

        private static GraphicsPath CreateRoundedRect(Rectangle bounds, int radius)
        {
            int diameter = radius * 2;
            GraphicsPath path = new GraphicsPath();
            Rectangle arc = new Rectangle(bounds.Location, new Size(diameter, diameter));

            path.AddArc(arc, 180, 90);
            arc.X = bounds.Right - diameter;
            path.AddArc(arc, 270, 90);
            arc.Y = bounds.Bottom - diameter;
            path.AddArc(arc, 0, 90);
            arc.X = bounds.Left;
            path.AddArc(arc, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
