// 生成 DeltaFilter 图标：白色小三角吉祥物 + 黑色圆角描边，风格对齐 xiaohei-ui 的极简黑白。
// 用法：csc /nologo /codepage:65001 /out:tools\IconGen.exe /r:System.Drawing.dll tools\IconGen.cs
//       然后 tools\IconGen.exe
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

static class IconGen
{
    static PointF[] Tri(float u)
    {
        return new PointF[] {
            new PointF(256 * u,  84 * u),
            new PointF(452 * u, 414 * u),
            new PointF( 60 * u, 414 * u)
        };
    }

    static Bitmap Render(int size)
    {
        Bitmap bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);
            float u = size / 512f;
            PointF[] pts = Tri(u);
            using (GraphicsPath p = new GraphicsPath())
            {
                p.AddPolygon(pts);
                using (SolidBrush wb = new SolidBrush(Color.White)) g.FillPath(wb, p);
                float ow = Math.Max(1.55f, 34f * u);
                using (Pen pen = new Pen(Color.FromArgb(24, 24, 27), ow))
                {
                    pen.LineJoin = LineJoin.Round;
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    g.DrawPath(pen, p);
                }
            }
            float er = Math.Max(1.05f, 15.5f * u);
            using (SolidBrush eb = new SolidBrush(Color.FromArgb(24, 24, 27)))
            {
                g.FillEllipse(eb, (207 * u) - er, (310 * u) - er, er * 2, er * 2);
                g.FillEllipse(eb, (305 * u) - er, (310 * u) - er, er * 2, er * 2);
            }
            if (size >= 28)
            {
                float sw = Math.Max(1.4f, 10.5f * u);
                using (Pen sp = new Pen(Color.FromArgb(24, 24, 27), sw))
                {
                    sp.StartCap = LineCap.Round;
                    sp.EndCap = LineCap.Round;
                    g.DrawArc(sp, 230 * u, 338 * u, 52 * u, 28 * u, 18, 144);
                }
            }
        }
        return bmp;
    }

    static void WriteIco(string path, int[] sizes)
    {
        List<Bitmap> bmps = new List<Bitmap>();
        List<byte[]> data = new List<byte[]>();
        foreach (int s in sizes)
        {
            Bitmap b = Render(s);
            bmps.Add(b);
            // 小尺寸用 32 位 DIB（兼容性最好），128/256 用 PNG 压缩，ICO 体积从 ~360 KB 降到 ~20 KB。
            data.Add(s >= 128 ? Png(b) : Dib(b));
        }
        using (FileStream fs = new FileStream(path, FileMode.Create, FileAccess.Write))
        using (BinaryWriter w = new BinaryWriter(fs))
        {
            w.Write((ushort)0); w.Write((ushort)1); w.Write((ushort)sizes.Length);
            int offset = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++)
            {
                int s = sizes[i];
                w.Write((byte)(s >= 256 ? 0 : s));
                w.Write((byte)(s >= 256 ? 0 : s));
                w.Write((byte)0); w.Write((byte)0);
                w.Write((ushort)1); w.Write((ushort)32);
                w.Write(data[i].Length); w.Write(offset);
                offset += data[i].Length;
            }
            foreach (byte[] d in data) w.Write(d);
        }
        foreach (Bitmap b in bmps) b.Dispose();
    }

    static byte[] Dib(Bitmap bmp)
    {
        int w = bmp.Width, h = bmp.Height;
        int maskStride = ((w + 31) / 32) * 4;
        int size = 40 + w * h * 4 + maskStride * h;
        byte[] buf = new byte[size];
        using (MemoryStream ms = new MemoryStream(buf))
        using (BinaryWriter bw = new BinaryWriter(ms))
        {
            bw.Write(40); bw.Write(w); bw.Write(h * 2);
            bw.Write((ushort)1); bw.Write((ushort)32);
            bw.Write(0); bw.Write(w * h * 4);
            bw.Write(0); bw.Write(0); bw.Write(0); bw.Write(0);
            BitmapData bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                byte[] row = new byte[w * 4];
                for (int y = h - 1; y >= 0; y--)
                {
                    System.Runtime.InteropServices.Marshal.Copy(IntPtr.Add(bd.Scan0, y * bd.Stride), row, 0, row.Length);
                    bw.Write(row);
                }
            }
            finally { bmp.UnlockBits(bd); }
            bw.Write(new byte[maskStride * h]);
        }
        return buf;
    }

    static byte[] Png(Bitmap bmp)
    {
        using (MemoryStream ms = new MemoryStream())
        {
            bmp.Save(ms, ImageFormat.Png);
            return ms.ToArray();
        }
    }

    [STAThread]
    static void Main()
    {
        string root = Directory.GetCurrentDirectory();
        string assets = Path.Combine(root, "assets");
        string docs = Path.Combine(root, "docs");
        Directory.CreateDirectory(assets);
        Directory.CreateDirectory(docs);
        WriteIco(Path.Combine(assets, "DeltaFilter.ico"), new int[] { 16, 24, 32, 48, 64, 128, 256 });
        using (Bitmap b = Render(256)) b.Save(Path.Combine(docs, "app-icon.png"), ImageFormat.Png);
        using (Bitmap b = Render(512)) b.Save(Path.Combine(assets, "icon-512.png"), ImageFormat.Png);
        Console.WriteLine("icon written: assets\\DeltaFilter.ico, assets\\icon-512.png, docs\\app-icon.png");
    }
}
