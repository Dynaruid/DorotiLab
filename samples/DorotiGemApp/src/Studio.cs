using System.Buffers.Binary;
using Doroti.Ui;
using Vector3 = System.Numerics.Vector3;
using static System.Math;

namespace DorotiGemApp;

// The photographed studio the stone, the book and the desk stand in. BakeStudio
// reduces the panorama to a small map for the stone to mirror and nine weights
// for the light that falls on paper and wood, kept as assets/studio.bin.
internal static class Studio
{
    // The map's texels, packed as the stone's shader reads them.
    public static readonly byte[] Texels;
    // The nine weights, each red, green and blue. See BakeStudio for the polynomial.
    public static readonly Vector3[] Sky = new Vector3[9];
    // The same weights as the page shader takes them.
    public static readonly byte[] SkyBytes = new byte[144];
    // Where most of the studio's light comes from, as an angle about the upright axis.
    private static readonly double key;

    static Studio()
    {
        using var stream = typeof(App).Assembly.GetManifestResourceStream("Gem.studio.bin")!;
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        float Read(int at) => BinaryPrimitives.ReadSingleLittleEndian(bytes.AsSpan(at));
        key = Read(8);
        for (int i = 0; i < 9; i++)
        {
            Sky[i] = new(Read(16 + i * 12), Read(20 + i * 12), Read(24 + i * 12));
            bytes.AsSpan(16 + i * 12, 12).CopyTo(SkyBytes.AsSpan(i * 16));
        }
        Texels = bytes[124..];
        // Not where they are declared: initializers there run before this body, while the weights are still zero.
        Cast = Adapted(Light(new Offset(1, 0), 0, 0, 1));
        Filter = new(Tinted(0xffffffff, Cast / Max(Cast.X, Max(Cast.Y, Cast.Z))));
    }

    // The studio turns about the upright axis until most of its light comes
    // from where the lamp stands, so shadows still fall along the beam.
    public static double Turn(Offset beam) => Atan2(-beam.dy, -beam.dx) - key;

    // What white paper facing n shows under the studio, in book space with z up. Level paper shows about one.
    public static Vector3 Light(Offset beam, double nx, double ny, double nz)
    {
        double length = Sqrt(nx * nx + ny * ny + nz * nz), turn = Turn(beam);
        float x = (float)((nx * Cos(turn) + ny * Sin(turn)) / length), y = (float)((ny * Cos(turn) - nx * Sin(turn)) / length);
        float z = (float)(nz / length);
        return Sky[0] + Sky[1] * y + Sky[2] * z + Sky[3] * x + Sky[4] * (x * y) + Sky[5] * (y * z) +
            Sky[6] * (3 * z * z - 1) + Sky[7] * (x * z) + Sky[8] * (x * x - y * y);
    }

    public static double Brightness(Vector3 light) => .2126 * light.X + .7152 * light.Y + .0722 * light.Z;

    // The colour the studio lends to everything level, as the eye half adapted to it sees it.
    public static Vector3 Cast { get; }

    // The same colour as a filter over a picture, which can only take light away.
    public static Color Filter { get; }

    // A colour of the scene as it shows under the studio.
    public static uint Tinted(uint color) => Tinted(color, Cast);

    public static uint Tinted(uint color, Vector3 light)
    {
        uint Channel(int shift, float by) => (uint)Clamp(Round(((color >> shift) & 255) * by), 0, 255);
        return color & 0xff000000 | Channel(16, light.X) << 16 | Channel(8, light.Y) << 8 | Channel(0, light.Z);
    }

    public static Vector3 Adapted(Vector3 light)
    {
        float brightness = (float)Brightness(light);
        return Vector3.Lerp(new Vector3(brightness), light, .5f);
    }
}
