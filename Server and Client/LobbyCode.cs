using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;

namespace MyKeyA
{
    // Turns the host's IPv4 address + port into a short code like "K7QM2-XRA4B" and back.
    // The code is only scrambled, not encrypted: it's there so players don't have to read IPs to each other.
    // Joining works on the same network, or over the internet with port forwarding / a virtual LAN (Radmin, ZeroTier...).
    internal static class LobbyCode
    {
        // Crockford base32: no I, L, O or U, so codes are easy to read out loud
        private const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
        private const ulong ScrambleKey = 0x2B7E_1516_28AEUL; // any 48-bit value
        private const ulong Multiplier = 0x5DEE_CE66_DUL;      // any odd number, spreads every input bit over the whole code
        private const ulong Mask48 = (1UL << 48) - 1;
        private const int CodeLength = 10;

        // Virtual adapters for local VMs, nobody can join through these
        private static readonly string[] IgnoredAdapters = { "Hyper-V", "VirtualBox", "VMware", "vEthernet", "WSL" };

        public static string Encode(IPAddress address, int port)
        {
            byte[] b = address.GetAddressBytes();

            ulong value =
                ((ulong)b[0] << 40) | ((ulong)b[1] << 32) |
                ((ulong)b[2] << 24) | ((ulong)b[3] << 16) |
                (ushort)port;

            value = Scramble(value);

            char[] chars = new char[CodeLength];
            for (int i = CodeLength - 1; i >= 0; i--)
            {
                chars[i] = Alphabet[(int)(value & 31)];
                value >>= 5;
            }

            return Format(new string(chars));
        }

        public static bool TryDecode(string code, out IPAddress address, out int port)
        {
            address = null;
            port = 0;

            string normalized = Normalize(code);
            if (normalized.Length != CodeLength)
                return false;

            ulong value = 0;
            foreach (char c in normalized)
            {
                int index = Alphabet.IndexOf(c);
                if (index < 0)
                    return false;

                value = (value << 5) | (uint)index;
            }

            // 10 characters hold 50 bits, a valid code only uses 48
            if ((value >> 48) != 0)
                return false;

            value = Unscramble(value);

            port = (int)(value & 0xFFFF);
            if (port == 0)
                return false;

            address = new IPAddress(new[]
            {
                (byte)(value >> 40), (byte)(value >> 32),
                (byte)(value >> 24), (byte)(value >> 16),
            });

            return true;
        }

        private static ulong Scramble(ulong value)
        {
            value ^= ScrambleKey;
            value ^= value >> 24;                  // fold the top half into the bottom half
            value = (value * Multiplier) & Mask48; // spread the bottom half into the top half
            value ^= value >> 24;
            return value;
        }

        private static ulong Unscramble(ulong value)
        {
            // Modular inverse of the multiplier (mod 2^64, Newton's method), undoes the multiplication
            ulong inverse = Multiplier;
            for (int i = 0; i < 5; i++)
                inverse *= 2 - Multiplier * inverse;

            // Same steps as Scramble, in reverse (x ^= x >> 24 undoes itself on 48 bits)
            value ^= value >> 24;
            value = (value * inverse) & Mask48;
            value ^= value >> 24;
            return value ^ ScrambleKey;
        }

        // Uppercases, removes dashes/spaces and fixes look-alike characters (O -> 0, I/L -> 1)
        public static string Normalize(string code)
        {
            var sb = new StringBuilder();

            foreach (char raw in code ?? "")
            {
                char c = char.ToUpperInvariant(raw);

                if (c == '-' || char.IsWhiteSpace(c))
                    continue;

                sb.Append(c switch
                {
                    'O' => '0',
                    'I' or 'L' => '1',
                    _ => c,
                });
            }

            return sb.ToString();
        }

        // "ABCDEFGHJK" -> "ABCDE-FGHJK" (anything else is returned normalized as-is)
        public static string Format(string code)
        {
            string normalized = Normalize(code);
            return normalized.Length == CodeLength
                ? normalized.Substring(0, 5) + "-" + normalized.Substring(5)
                : normalized;
        }

        // IPv4 addresses of this PC that others could connect to.
        // The one used for the internet/router (normal Wi-Fi/Ethernet) comes first, virtual LANs (Radmin, ZeroTier...) after.
        public static List<(string NetworkName, IPAddress Address)> GetLocalAddresses()
        {
            IPAddress primary = GetPrimaryAddress();
            var result = new List<(string NetworkName, IPAddress Address)>();

            foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up ||
                    ni.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                    IgnoredAdapters.Any(name =>
                        ni.Name.Contains(name, System.StringComparison.OrdinalIgnoreCase) ||
                        ni.Description.Contains(name, System.StringComparison.OrdinalIgnoreCase)))
                    continue;

                foreach (UnicastIPAddressInformation info in ni.GetIPProperties().UnicastAddresses)
                {
                    IPAddress ip = info.Address;
                    byte[] bytes = ip.GetAddressBytes();

                    if (ip.AddressFamily != AddressFamily.InterNetwork ||
                        (bytes[0] == 169 && bytes[1] == 254)) // self-assigned, not reachable
                        continue;

                    result.Add((ni.Name, ip));
                }
            }

            result = result
                .OrderByDescending(r => r.Address.Equals(primary))
                .ToList();

            if (result.Count == 0)
                result.Add(("This PC only", IPAddress.Loopback));

            return result;
        }

        // The address Windows would use to reach the internet. Connecting a UDP socket sends no data.
        private static IPAddress GetPrimaryAddress()
        {
            try
            {
                using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                socket.Connect("8.8.8.8", 53);
                return (socket.LocalEndPoint as IPEndPoint)?.Address;
            }
            catch (SocketException)
            {
                return null;
            }
        }
    }
}
