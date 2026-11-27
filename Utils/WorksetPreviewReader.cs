using System.IO;
using System.IO.Compression;
using System.Text;
using OpenMcdf;

namespace AlterTools.Utils;

public static class WorksetPreviewReader
{
    private const int PageDataSize = 64896;
    private const int PageOverhead = 353;
    private const int UserWorksetType = 0;

    private static readonly Encoding WorksetNameEncoding =
        new UnicodeEncoding(bigEndian: false, byteOrderMark: false, throwOnInvalidBytes: true);

    /// <summary>
    /// Reads saved user worksets from a project RVT without loading it in Revit.
    /// The stream layout is undocumented. Tested on Revit 2022 and 2024 files.
    /// Requires OpenMcdf 3.x.
    /// </summary>
    public static IReadOnlyList<AltWorksetPreview> ReadUserWorksets(string rvtPath)
    {
        using RootStorage root = RootStorage.OpenRead(rvtPath);
        Storage global = root.OpenStorage("Global");
        using CfbStream table = global.OpenStream("PartitionTable");
        using MemoryStream compressed = ReadPageData(table);
        using GZipStream inflated = new(compressed, CompressionMode.Decompress);
        using BinaryReader reader = new(inflated);

        reader.ReadUInt16(); // Serialized class tag. It varies across Revit releases.
        if (reader.ReadUInt32() != 1)
            throw new InvalidDataException("Unrecognized RVT partition table header.");

        int count = reader.ReadInt32();
        if (count < 0)
            throw new InvalidDataException("Invalid RVT partition table entry count.");

        List<AltWorksetPreview> worksets = [];
        HashSet<int> seenIds = [];
        for (int index = 0; index < count; index++)
        {
            Guid uniqueId = new(ReadRequiredBytes(reader, 16));
            int id = reader.ReadInt32();
            ReadRequiredBytes(reader, 12);
            int partitionType = reader.ReadInt32();
            byte flags = reader.ReadByte();
            int nameLength = reader.ReadInt32();
            if (id < 0 || !seenIds.Add(id) || flags > 1 ||
                nameLength < 1 || nameLength > short.MaxValue)
            {
                throw new InvalidDataException("Unrecognized RVT partition table entry.");
            }

            string name = WorksetNameEncoding.GetString(
                ReadRequiredBytes(reader, nameLength * 2));
            if (string.IsNullOrWhiteSpace(name) || name.IndexOf('\0') >= 0)
                throw new InvalidDataException("Invalid RVT partition name.");

            reader.ReadUInt32();
            if (partitionType == UserWorksetType)
                worksets.Add(new AltWorksetPreview(id, uniqueId, name));
        }

        ReadRequiredBytes(reader, 16);
        if (inflated.ReadByte() != -1)
            throw new InvalidDataException("Unrecognized RVT partition table footer.");

        worksets.Sort((left, right) => left.Id.CompareTo(right.Id));
        return worksets;
    }

    private static MemoryStream ReadPageData(Stream stream)
    {
        const int gzipOffset = 8;
        const int pageSize = PageDataSize + PageOverhead;
        MemoryStream data = new();
        try
        {
            using BinaryReader reader = new(stream, Encoding.UTF8, leaveOpen: true);
            while (stream.Length - stream.Position >= pageSize)
            {
                byte[] page = ReadRequiredBytes(reader, PageDataSize);
                data.Write(page, 0, page.Length);
                stream.Seek(PageOverhead, SeekOrigin.Current);
            }

            byte[] tail = ReadRequiredBytes(reader, (int)(stream.Length - stream.Position));
            data.Write(tail, 0, tail.Length);
            data.Position = gzipOffset;
            if (data.ReadByte() != 0x1f || data.ReadByte() != 0x8b || data.ReadByte() != 8)
                throw new InvalidDataException("Unrecognized RVT partition table compression.");

            data.Position = gzipOffset;
            return data;
        }
        catch
        {
            data.Dispose();
            throw;
        }
    }

    private static byte[] ReadRequiredBytes(BinaryReader reader, int count)
    {
        byte[] result = reader.ReadBytes(count);
        return result.Length != count
            ? throw new EndOfStreamException("The RVT partition table is truncated.")
            : result;
    }
}

public class AltWorksetPreview
{
    public int Id { get; set; }
    public Guid UniqueId { get; set; }
    public string Name { get; set; }

    public AltWorksetPreview(int id, Guid uniqueId, string name)
    {
        Id = id;
        UniqueId = uniqueId;
        Name = name;
    }

    public AltWorksetPreview()
    {
    }
}