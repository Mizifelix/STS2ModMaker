using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Maker.Core;

sealed class PckArchive
{
    public record Entry(long Offset, long Length, byte[] Md5);
    public readonly Dictionary<string, Entry> Entries = new(StringComparer.Ordinal);
    public long DirectoryOffset { get; }
    readonly string file;
    const int Header = 112;
    static readonly uint[] Signature = [0x43504447, 3, 4, 5, 1, 2];

    public PckArchive(string path)
    {
        file = path;
        using var s = File.OpenRead(path);
        using var b = new BinaryReader(s);
        foreach (var v in Signature)
            if (b.ReadUInt32() != v) throw new InvalidDataException("需要 GDPC v3 / 4.5.1 / flags 2");
        long start = b.ReadInt64();
        DirectoryOffset = b.ReadInt64();
        if (start < Header || DirectoryOffset < start || DirectoryOffset > s.Length - 4)
            throw new InvalidDataException("PCK 目录偏移越界");
        s.Position = DirectoryOffset;
        int count = b.ReadInt32();
        if (count < 0 || count > (s.Length - s.Position) / 40) throw new InvalidDataException("PCK 条目数越界");
        for (int i = 0; i < count; i++)
        {
            int n = b.ReadInt32();
            if (n is <= 0 or > 65536 || n % 4 != 0) throw new InvalidDataException("PCK 路径长度错误");
            var name = Encoding.UTF8.GetString(b.ReadBytes(n)).TrimEnd('\0');
            long offset = checked(start + b.ReadInt64()), size = b.ReadInt64();
            var hash = b.ReadBytes(16);
            if (offset < start || size < 0 || offset > DirectoryOffset - size || b.ReadUInt32() != 0)
                throw new InvalidDataException("不支持的条目或数据溢出：" + name);
            Entries.Add(name, new(offset, size, hash));
        }
    }

    public byte[] Read(string name)
    {
        var e = Entries[name];
        using var stream = File.OpenRead(file);
        stream.Position = e.Offset;
        byte[] bytes = new byte[checked((int)e.Length)];
        stream.ReadExactly(bytes);
        if (!MD5.HashData(bytes).AsSpan().SequenceEqual(e.Md5)) throw new InvalidDataException("MD5 不符：" + name);
        return bytes;
    }
    public string Text(string path) => Encoding.UTF8.GetString(Read(path)).TrimStart('\uFEFF');

    public static PckArchive Pack(string path, Dictionary<string, byte[]> files)
    {
        using (var stream = File.Create(path))
        using (var w = new BinaryWriter(stream))
        {
            void Align() { while (stream.Position % 16 != 0) w.Write((byte)0); }
            foreach (uint v in Signature) w.Write(v);
            w.Write((long)Header);
            w.Write(new byte[Header - 32]);
            var list = new List<(string name, long start, byte[] data)>();
            foreach (var (name, data) in files.OrderBy(x => x.Key, StringComparer.Ordinal))
            {
                Align();
                list.Add((name, stream.Position - Header, data));
                w.Write(data);
            }
            Align();
            long directory = stream.Position;
            stream.Position = 32;
            w.Write(directory);
            stream.Position = directory;
            w.Write(list.Count);
            foreach (var (name, start, data) in list)
            {
                var utf = Encoding.UTF8.GetBytes(name);
                int padded = (utf.Length + 3) & ~3;
                w.Write(padded);
                w.Write(utf);
                w.Write(new byte[padded - utf.Length]);
                w.Write(start);
                w.Write((long)data.Length);
                w.Write(MD5.HashData(data));
                w.Write(0);
            }
        }
        var pck = new PckArchive(path);
        foreach (var (name, data) in files)
            if (pck.Entries[name].Offset % 16 != 0 || !pck.Read(name).AsSpan().SequenceEqual(data))
                throw new InvalidDataException("回读失败：" + name);
        return pck;
    }

    // Godot 4 CompressedTexture2D: raw RGBA8, one image, no mipmaps, no importer needed.
    public static void CheckPng(byte[] png)
    {
        if (png.Length < 24 || !png.AsSpan(0,8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10}) ||
            BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(16)) is 0 or > 4096 ||
            BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(20)) is 0 or > 4096)
            throw new InvalidDataException("请选择 1–4096 像素的 PNG");
    }
    public static byte[] Texture(byte[] png)
    {
        CheckPng(png);
        using var input = new MemoryStream(png);
        using var bmp = new Bitmap(input);
        int width = bmp.Width, height = bmp.Height;
        byte[] tex = new byte[52 + width * height * 4];
        using var w = new BinaryWriter(new MemoryStream(tex));
        w.Write("GST2"u8); w.Write(1); w.Write(width); w.Write(height); w.Write(0); w.Write(-1);
        w.Write(new byte[16]); w.Write((ushort)width); w.Write((ushort)height); w.Write(0); w.Write(5); // Godot Image.Format.Rgba8; four bytes per pixel.
        var bits = bmp.LockBits(new Rectangle(0,0,width,height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        for (int y = 0; y < height; y++) Marshal.Copy(bits.Scan0 + y * bits.Stride, tex, 52 + y * width * 4, width * 4);
        bmp.UnlockBits(bits);
        for (int i = 52; i < tex.Length; i += 4) (tex[i], tex[i+2]) = (tex[i+2], tex[i]);
        return tex;
    }

    // In-memory previews only. Original texture bytes are never put in a mod.
    public object Preview(string art)
    {
        string png = art.Replace("images/atlases/card_atlas.sprites/", "images/packed/card_portraits/")
                        .Replace("images/atlases/relic_atlas.sprites/", "images/relics/").Replace(".tres", ".png");
        var match = Regex.Match(Text(png + ".import"), "path(?:[.]bptc)?=\"res://([^\"]+\\.ctex)\"");
        if (!match.Success) throw new InvalidDataException("该资源没有可预览的纹理");
        byte[] t = Read(match.Groups[1].Value);
        int format = BitConverter.ToInt32(t,36);
        int offset = format == 0 ? 52 : 56;
        return new { format, width=BitConverter.ToUInt16(t,40), height=BitConverter.ToUInt16(t,42),
            pixels=BitConverter.ToInt32(t,48), data=Convert.ToBase64String(t,offset,t.Length-offset) };
    }
}