using System;

namespace ActDifficultyScaler;

/// <summary>
/// 跨進程、跨機器 100% 確定性的雜湊工具（64-bit FNV-1a）。
/// 注意：.NET Core / .NET 8+ 內建的 <see cref="HashCode.Combine{T1, T2}"/> 與 <see cref="string.GetHashCode()"/>
/// 每次啟動進程都會注入隨機鹽值（HashDoS 防護），絕對不可用於聯機 RNG 種子！
/// </summary>
public static class DeterministicHash
{
    private const ulong OffsetBasis = 14695981039346656037UL;
    private const ulong Prime = 1099511628211UL;

    private static ulong FeedByte(ulong hash, byte b)
    {
        unchecked
        {
            return (hash ^ b) * Prime;
        }
    }

    private static ulong FeedInt32(ulong hash, int value)
    {
        unchecked
        {
            uint v = (uint)value;
            hash = FeedByte(hash, (byte)(v & 0xFF));
            hash = FeedByte(hash, (byte)((v >> 8) & 0xFF));
            hash = FeedByte(hash, (byte)((v >> 16) & 0xFF));
            hash = FeedByte(hash, (byte)((v >> 24) & 0xFF));
            return hash;
        }
    }

    private static ulong FeedUInt64(ulong hash, ulong value)
    {
        unchecked
        {
            for (int i = 0; i < 8; i++)
            {
                hash = FeedByte(hash, (byte)((value >> (i * 8)) & 0xFF));
            }

            return hash;
        }
    }

    private static ulong FeedString(ulong hash, string? value)
    {
        if (value == null)
        {
            return FeedByte(hash, 0xFF);
        }

        hash = FeedInt32(hash, value.Length);
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            hash = FeedByte(hash, (byte)(c & 0xFF));
            hash = FeedByte(hash, (byte)((c >> 8) & 0xFF));
        }

        return FeedByte(hash, 0x00);
    }

    private static ulong FeedObject(ulong hash, object? value)
    {
        return value switch
        {
            null => FeedByte(hash, 0xFE),
            string s => FeedString(hash, s),
            int i => FeedInt32(hash, i),
            uint u => FeedInt32(hash, unchecked((int)u)),
            long l => FeedUInt64(hash, unchecked((ulong)l)),
            ulong ul => FeedUInt64(hash, ul),
            short s16 => FeedInt32(hash, s16),
            ushort u16 => FeedInt32(hash, u16),
            byte b => FeedByte(hash, b),
            bool bo => FeedByte(hash, bo ? (byte)1 : (byte)0),
            Enum e => FeedUInt64(hash, Convert.ToUInt64(e)),
            _ => FeedString(hash, value.ToString())
        };
    }

    private static int FinalizeInt32(ulong hash)
    {
        unchecked
        {
            return (int)(hash ^ (hash >> 32));
        }
    }

    public static int Combine(object? v1, object? v2)
    {
        ulong h = OffsetBasis;
        h = FeedObject(h, v1);
        h = FeedObject(h, v2);
        return FinalizeInt32(h);
    }

    public static int Combine(object? v1, object? v2, object? v3)
    {
        ulong h = OffsetBasis;
        h = FeedObject(h, v1);
        h = FeedObject(h, v2);
        h = FeedObject(h, v3);
        return FinalizeInt32(h);
    }

    public static int Combine(object? v1, object? v2, object? v3, object? v4)
    {
        ulong h = OffsetBasis;
        h = FeedObject(h, v1);
        h = FeedObject(h, v2);
        h = FeedObject(h, v3);
        h = FeedObject(h, v4);
        return FinalizeInt32(h);
    }

    public static int Combine(object? v1, object? v2, object? v3, object? v4, object? v5)
    {
        ulong h = OffsetBasis;
        h = FeedObject(h, v1);
        h = FeedObject(h, v2);
        h = FeedObject(h, v3);
        h = FeedObject(h, v4);
        h = FeedObject(h, v5);
        return FinalizeInt32(h);
    }

    public static int Combine(object? v1, object? v2, object? v3, object? v4, object? v5, object? v6)
    {
        ulong h = OffsetBasis;
        h = FeedObject(h, v1);
        h = FeedObject(h, v2);
        h = FeedObject(h, v3);
        h = FeedObject(h, v4);
        h = FeedObject(h, v5);
        h = FeedObject(h, v6);
        return FinalizeInt32(h);
    }

    /// <summary>
    /// 永遠回傳非負 32-bit 整數（避免 Math.Abs(int.MinValue) 溢位）。
    /// </summary>
    public static int CombineNonNegative(object? v1, object? v2, object? v3) =>
        Combine(v1, v2, v3) & 0x7FFFFFFF;

    public static int CombineNonNegative(object? v1, object? v2, object? v3, object? v4) =>
        Combine(v1, v2, v3, v4) & 0x7FFFFFFF;
}
