using System;

namespace Raid.Voice
{
    // All integers are little-endian. Epochs belong to lobby memberships, not microphones.
    public static class VoicePacket
    {
        public const int Header = 31, MaxPayload = 4096;
        public static void Write(byte[] data, ulong lobby, ulong senderEpoch, ulong receiverEpoch, uint seq, int length)
        {
            data[0] = 1;
            Put(data, 1, lobby, 8);
            Put(data, 9, senderEpoch, 8);
            Put(data, 17, receiverEpoch, 8);
            Put(data, 25, seq, 4);
            Put(data, 29, (uint)length, 2);
        }

        public static bool Read(byte[] data, int bytes, ulong lobby, ulong senderEpoch, ulong receiverEpoch, out uint seq)
        {
            seq = 0;
            if (data == null || bytes <= Header || bytes > data.Length || bytes > Header + MaxPayload ||
                lobby == 0 || senderEpoch == 0 || receiverEpoch == 0 || data[0] != 1 ||
                Get(data, 1, 8) != lobby || Get(data, 9, 8) != senderEpoch || Get(data, 17, 8) != receiverEpoch ||
                Get(data, 29, 2) != (ulong)(bytes - Header)) return false;
            seq = (uint)Get(data, 25, 4);
            return true;
        }

        static void Put(byte[] data, int offset, ulong value, int width)
        {
            for (int i = 0; i < width; ++i) { data[offset+i] = (byte)value; value >>= 8; }
        }
        static ulong Get(byte[] data, int offset, int width)
        {
            ulong value = 0;
            for (int i = width - 1; i >= 0; --i) value = (value << 8) | data[offset+i];
            return value;
        }
    }

    // Limit both decoder work and bytes, including malformed packets from a known participant.
    public sealed class VoiceBudget
    {
        double updated, packets = 12, bytes = 8192;
        public bool Admit(int length, double now)
        {
            double elapsed = Math.Max(0, now - updated);
            updated = now;
            packets = Math.Min(12, packets + elapsed * 75);
            bytes = Math.Min(8192, bytes + elapsed * 12000);
            if (length <= 0 || packets < 1 || length > bytes) return false;
            packets--; bytes -= length;
            return true;
        }
    }
}
