using System;
using System.IO;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

// Build task, not part of the app. It reduces a Radiance panorama to the small
// map the stone's shader carries in its uniforms: the sky from the zenith down
// to Span degrees, Width by Height texels, each packed as RGB9E5.
//
// The file is Width, Height (int32), the azimuth most of the light comes from and the
// span in radians (float32), nine red, green and blue weights for the light
// that falls on a surface (float32), then the texels row by row from the zenith.
// Everything is scaled so that white paper lying under the studio shows as one,
// and balanced by Balance, from none to all, towards showing it without a tint.
//
// The nine weights give what white paper facing (x, y, z) shows, z being up:
// w0 + w1 y + w2 z + w3 x + w4 xy + w5 yz + w6 (3zz - 1) + w7 xz + w8 (xx - yy).
// They are the panorama's first nine spherical harmonics, each band weighted
// for a matt surface. Below the horizon stands the desk, which gives back a
// part of what it receives.
public sealed class BakeStudio : Task
{
    [Required] public string Source { get; set; }
    [Required] public string Output { get; set; }
    [Required] public int Width { get; set; }
    [Required] public int Height { get; set; }
    [Required] public double Span { get; set; }
    public double Balance { get; set; }

    public override bool Execute()
    {
        try
        {
            int w, h;
            float[] image = Read(File.ReadAllBytes(Source), out w, out h);
            double span = Span * Math.PI / 180;
            var sum = new double[Width * Height * 3];
            var weight = new double[Width * Height];
            double white = 0, keyX = 0, keyY = 0;
            var above = new double[3];
            for (int y = 0; y < h / 2; y++)
            {
                double polar = (y + .5) / h * Math.PI, share = Math.Sin(polar) * Math.Cos(polar);
                for (int x = 0; x < w; x++)
                    for (int k = 0; k < 3; k++) above[k] += image[(y * w + x) * 3 + k] * share;
            }
            // What the desk gives back is a third of the light on it, spread evenly.
            for (int k = 0; k < 3; k++) above[k] *= (Math.PI / h) * (2 * Math.PI / w) / Math.PI * Bounce;
            // The camera's white balance: level paper loses the studio's own colour.
            double grey = .2126 * above[0] + .7152 * above[1] + .0722 * above[2];
            var balance = new double[3];
            for (int k = 0; k < 3; k++) balance[k] = grey > 0 && above[k] > 0 ? 1 / (1 + Balance * (above[k] / grey - 1)) : 1;
            var sky = new double[27];
            for (int y = 0; y < h; y++)
            {
                double polar = (y + .5) / h * Math.PI;
                // Each pixel of a row covers the same solid angle, less towards the poles.
                double solid = Math.Sin(polar) * (Math.PI / h) * (2 * Math.PI / w);
                int row = (int)(polar / span * Height);
                for (int x = 0; x < w; x++)
                {
                    int at = (y * w + x) * 3;
                    double r = image[at] * balance[0], g = image[at + 1] * balance[1], b = image[at + 2] * balance[2];
                    double light = .2126 * r + .7152 * g + .0722 * b;
                    double azimuth = ((x + .5) / w - .5) * 2 * Math.PI, level = Math.Sin(polar);
                    double dx = level * Math.Cos(azimuth), dy = level * Math.Sin(azimuth), dz = Math.Cos(polar);
                    bool desk = polar >= Math.PI / 2;
                    for (int i = 0; i < 9; i++)
                    {
                        double basis = Basis(i, dx, dy, dz) * solid;
                        sky[i * 3] += (desk ? above[0] * balance[0] : r) * basis;
                        sky[i * 3 + 1] += (desk ? above[1] * balance[1] : g) * basis;
                        sky[i * 3 + 2] += (desk ? above[2] * balance[2] : b) * basis;
                    }
                    if (!desk)
                    {
                        white += light * Math.Cos(polar) * solid / Math.PI;
                        // Shadows fall away from where most of the light comes from, wherever the brightest lamp is.
                        keyX += light * solid * dx;
                        keyY += light * solid * dy;
                    }
                    if (row >= Height) continue;
                    int cell = row * Width + x * Width / w;
                    sum[cell * 3] += r * solid;
                    sum[cell * 3 + 1] += g * solid;
                    sum[cell * 3 + 2] += b * solid;
                    weight[cell] += solid;
                }
            }
            if (!(white > 0)) throw new InvalidDataException("The panorama is black above the horizon.");
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(Output)));
            using (var file = new BinaryWriter(File.Create(Output)))
            {
                file.Write(Width);
                file.Write(Height);
                file.Write((float)Math.Atan2(keyY, keyX));
                file.Write((float)span);
                for (int i = 0; i < 27; i++) file.Write((float)(sky[i] * Band[i / 3] / white));
                for (int i = 0; i < weight.Length; i++)
                {
                    double scale = weight[i] > 0 ? 1 / (weight[i] * white) : 0;
                    file.Write(Pack(sum[i * 3] * scale, sum[i * 3 + 1] * scale, sum[i * 3 + 2] * scale));
                }
            }
            return true;
        }
        catch (Exception e) when (e is IOException || e is InvalidDataException || e is UnauthorizedAccessException)
        {
            Log.LogError("Studio panorama {0}: {1}", Source, e.Message);
            return false;
        }
    }

    private const double Bounce = .33;

    // Each harmonic as the polynomial the file names, without its constant.
    private static double Basis(int i, double x, double y, double z)
    {
        switch (i)
        {
            case 0: return 1;
            case 1: return y;
            case 2: return z;
            case 3: return x;
            case 4: return x * y;
            case 5: return y * z;
            case 6: return 3 * z * z - 1;
            case 7: return x * z;
            default: return x * x - y * y;
        }
    }

    // The square of each harmonic's constant, times what a matt surface keeps of its band:
    // all of the first, two thirds of the second, a quarter of the third.
    private static readonly double[] Band =
    {
        .282095 * .282095, .488603 * .488603 * 2 / 3, .488603 * .488603 * 2 / 3, .488603 * .488603 * 2 / 3,
        1.092548 * 1.092548 / 4, 1.092548 * 1.092548 / 4, .315392 * .315392 / 4, 1.092548 * 1.092548 / 4,
        .546274 * .546274 / 4
    };

    // Three nine-bit mantissas share one five-bit exponent: value = mantissa * 2^(exponent - 24).
    private static uint Pack(double r, double g, double b)
    {
        const double Most = 511.0 / 512 * 65536;
        r = Math.Min(Math.Max(r, 0), Most);
        g = Math.Min(Math.Max(g, 0), Most);
        b = Math.Min(Math.Max(b, 0), Most);
        double top = Math.Max(r, Math.Max(g, b));
        int exponent = Math.Max(-16, (int)Math.Floor(Math.Log(Math.Max(top, 1e-30), 2))) + 16;
        if (Math.Floor(top / Math.Pow(2, exponent - 24) + .5) == 512) exponent++;
        double step = Math.Pow(2, exponent - 24);
        return (uint)Math.Floor(r / step + .5) | (uint)Math.Floor(g / step + .5) << 9 |
            (uint)Math.Floor(b / step + .5) << 18 | (uint)exponent << 27;
    }

    // Radiance RGBE, top row first, as flat or run-length coded scanlines.
    private static float[] Read(byte[] data, out int width, out int height)
    {
        int at = 0;
        Func<string> line = () =>
        {
            int start = at;
            while (at < data.Length && data[at] != '\n') at++;
            return System.Text.Encoding.ASCII.GetString(data, start, at++ - start);
        };
        if (!line().StartsWith("#?")) throw new InvalidDataException("Not a Radiance picture.");
        string format = null;
        for (string text = line(); text.Length != 0 && at < data.Length; text = line())
            if (text.StartsWith("FORMAT=")) format = text.Substring(7);
        if (format != "32-bit_rle_rgbe") throw new InvalidDataException("Only 32-bit_rle_rgbe pictures are read.");
        string[] size = line().Split(' ');
        if (size.Length != 4 || size[0] != "-Y" || size[2] != "+X" || !int.TryParse(size[1], out height) ||
            !int.TryParse(size[3], out width) || width <= 0 || height <= 0)
            throw new InvalidDataException("Only pictures stored top row first are read.");

        var image = new float[width * height * 3];
        var scan = new byte[width * 4];
        for (int y = 0; y < height; y++)
        {
            if (at + 4 > data.Length) throw new InvalidDataException("The picture ends early.");
            bool coded = width >= 8 && width < 32768 && data[at] == 2 && data[at + 1] == 2 &&
                (data[at + 2] << 8 | data[at + 3]) == width;
            if (coded)
            {
                at += 4;
                for (int channel = 0; channel < 4; channel++)
                    for (int x = 0; x < width;)
                    {
                        if (at >= data.Length) throw new InvalidDataException("The picture ends early.");
                        int count = data[at++];
                        bool run = count > 128;
                        if (run) count -= 128;
                        if (count == 0 || x + count > width || at + (run ? 1 : count) > data.Length)
                            throw new InvalidDataException("A scanline is damaged.");
                        for (int i = 0; i < count; i++) scan[(x++) * 4 + channel] = run ? data[at] : data[at + i];
                        at += run ? 1 : count;
                    }
            }
            else
            {
                if (at + width * 4 > data.Length) throw new InvalidDataException("The picture ends early.");
                Array.Copy(data, at, scan, 0, width * 4);
                at += width * 4;
            }
            for (int x = 0; x < width; x++)
            {
                int e = scan[x * 4 + 3];
                if (e == 0) continue;
                float scale = (float)Math.Pow(2, e - 136);
                int to = (y * width + x) * 3;
                image[to] = scan[x * 4] * scale;
                image[to + 1] = scan[x * 4 + 1] * scale;
                image[to + 2] = scan[x * 4 + 2] * scale;
            }
        }
        return image;
    }
}
