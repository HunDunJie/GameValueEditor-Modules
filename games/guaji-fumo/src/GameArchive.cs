using System.Buffers.Binary;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;

namespace GameValueEditor.Modules.GuajiFumo;

internal static class GameArchive
{
    internal static string Read(string path, string entryPath)
    {
        using var stream = File.OpenRead(path);
        Span<byte> prefix = stackalloc byte[8]; stream.ReadExactly(prefix);
        var size = BinaryPrimitives.ReadUInt32LittleEndian(prefix[4..]);
        if (size < 8 || size > 4 * 1024 * 1024 || size > stream.Length - 8) throw new InvalidDataException("游戏包目录无效。");
        var header = new byte[(int)size]; stream.ReadExactly(header);
        var length = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(4));
        if (length == 0 || length > size - 8) throw new InvalidDataException("游戏包目录长度无效。");
        using var table = JsonDocument.Parse(header.AsMemory(8, (int)length));
        var entry = table.RootElement;
        foreach (var part in entryPath.Split('/')) entry = entry.GetProperty("files").GetProperty(part);
        if (entry.TryGetProperty("unpacked", out var unpacked) && unpacked.GetBoolean()) throw new InvalidDataException("游戏代码不在安装包内。");
        var count = entry.GetProperty("size").GetInt64();
        var offset = long.Parse(entry.GetProperty("offset").GetString()!, CultureInfo.InvariantCulture);
        var position = checked(8L + size + offset);
        if (count < 0 || count > 8 * 1024 * 1024 || offset < 0 || position > stream.Length - count) throw new InvalidDataException("游戏代码长度无效。");
        stream.Position = position; var bytes = new byte[(int)count]; stream.ReadExactly(bytes);
        return Encoding.UTF8.GetString(bytes);
    }
}
