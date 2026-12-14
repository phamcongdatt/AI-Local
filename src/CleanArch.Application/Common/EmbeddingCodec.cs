using System.Runtime.InteropServices;

namespace CleanArch.Application.Common;

/// <summary>Chuyển vector embedding qua lại với byte[] (float32, little-endian) để lưu cột varbinary.</summary>
public static class EmbeddingCodec
{
    public static byte[] ToBytes(ReadOnlySpan<float> vector) => MemoryMarshal.AsBytes(vector).ToArray();

    public static float[] ToFloats(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length % sizeof(float) != 0)
            throw new ArgumentException("Độ dài dữ liệu embedding không hợp lệ.", nameof(bytes));
        return MemoryMarshal.Cast<byte, float>(bytes).ToArray();
    }
}
