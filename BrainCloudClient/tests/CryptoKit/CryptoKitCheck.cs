// Copyright 2026 bitHeads, Inc. All Rights Reserved.
//----------------------------------------------------
// brainCloud client source code
//----------------------------------------------------

// Run by check_cryptokit.sh, which compiles the library's direct connect files for each kind of build:
//   gen <file> <count>                               managed build: write cases from ManagedChaCha20Poly1305
//   verify <file> <implementation> compiled|absent   check that implementation against the cases, and
//                                                    whether the library's own cipher is in the build
//   missing                                          Mac player without the plugin: no chacha20-poly1305
//   none                                             encryption not defined: no chacha20-poly1305
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using BrainCloud.Internal;

static class CryptoKitCheck
{
    const string CHACHA = DirectPacket.CIPHER_CHACHA20_POLY1305;
    const string HMAC = DirectPacket.CIPHER_HMAC_SHA256;
    static int s_failures = 0;

    static int Main(string[] in_args)
    {
        switch (in_args[0])
        {
            case "gen": generate(in_args[1], int.Parse(in_args[2])); break;
            case "verify": verify(in_args[1], in_args[2], in_args[3] == "compiled"); break;
            case "missing": missing(); break;
            case "none": none(); break;
            default: throw new ArgumentException(in_args[0]);
        }
        string what = string.Join(" ", in_args.Where(a => !a.Contains("/")));
        Console.WriteLine(s_failures == 0 ? "PASS " + what : "FAIL " + what + ": " + s_failures + " failures");
        return s_failures == 0 ? 0 : 1;
    }

    static void expect(bool in_ok, string in_what)
    {
        if (in_ok) return;
        if (++s_failures <= 20) Console.WriteLine("  failed: " + in_what);
    }

    // Writes in_count cases from the managed implementation, one per line:
    // aead key nonce aad offset buffer sealed | datagram key sender receiver epoch sequence packet datagram
    static void generate(string in_path, int in_count)
    {
        expect(implementation() == "ManagedChaCha20Poly1305", "managed build uses ManagedChaCha20Poly1305");
        var random = new Random(15734);
        using (var writer = new StreamWriter(in_path))
        {
            for (int i = 0; i < in_count; ++i)
            {
                byte[] key = bytes(random, 32), nonce = bytes(random, 12);
                byte[] aad = bytes(random, random.Next(3) == 0 ? 0 : random.Next(1, 40));
                int offset = random.Next(0, 20), length = lengthFor(random, i);
                byte[] buffer = bytes(random, offset + length + random.Next(0, 5));
                byte[] sealedBytes = DirectCipher.For(CHACHA).Seal(key, nonce, aad, buffer, offset, length);
                writer.WriteLine(string.Join(" ", "aead", hex(key), hex(nonce), hex(aad), offset, length, hex(buffer), hex(sealedBytes)));

                byte[] packetKey = bytes(random, 32), epoch = bytes(random, 8), packet = bytes(random, lengthFor(random, i + 1));
                int sender = random.Next(256), receiver = random.Next(256);
                ulong sequence = (ulong)random.Next() * (ulong)random.Next(1, 1000);
                byte[] datagram = DirectPacket.Seal(CHACHA, packetKey, sender, receiver, epoch, sequence, packet, 0, packet.Length);
                writer.WriteLine(string.Join(" ", "datagram", hex(packetKey), sender, receiver, hex(epoch), sequence, hex(packet), hex(datagram)));
            }
        }
    }

    // Checks this build's implementation against the managed cases, through DirectCipher and DirectPacket
    static void verify(string in_path, string in_implementation, bool in_managedCompiled)
    {
        expectManagedCipher(in_managedCompiled);
        IDirectAead aead = DirectCipher.For(CHACHA);
        expect(implementation() == in_implementation, "uses " + in_implementation + ", got " + implementation());
        expect(DirectCipher.ChaCha20Poly1305Missing == null && DirectCipher.TakeChaCha20Poly1305MissingNote() == null, "nothing to log when it has one");
        if (aead == null) return;
        expect(DirectPacket.SupportedCiphers.SequenceEqual(new[] { CHACHA, HMAC }), "offers chacha20-poly1305 then hmac-sha256");

        // RFC 8439 2.8.2
        byte[] key = unhex("808182838485868788898a8b8c8d8e8f909192939495969798999a9b9c9d9e9f");
        byte[] nonce = unhex("070000004041424344454647");
        byte[] aad = unhex("50515253c0c1c2c3c4c5c6c7");
        byte[] plaintext = Encoding.ASCII.GetBytes("Ladies and Gentlemen of the class of '99: If I could offer you only one tip for the future, sunscreen would be it.");
        string sealedHex = hex(aead.Seal(key, nonce, aad, plaintext, 0, plaintext.Length));
        expect(sealedHex.StartsWith("d31a8d34648e60db7b86afbc53ef7ec2") && sealedHex.EndsWith("1ae10b594f09e26a7e902ecbd0600691"), "RFC 8439 2.8.2");

        int aeadCases = 0, datagramCases = 0;
        var random = new Random(8439);
        foreach (string line in File.ReadLines(in_path))
        {
            string[] f = line.Split(' ');
            if (f[0] == "aead")
            {
                byte[] k = unhex(f[1]), n = unhex(f[2]), a = unhex(f[3]), buffer = unhex(f[6]), expected = unhex(f[7]);
                int offset = int.Parse(f[4]), length = int.Parse(f[5]);
                byte[] plain = buffer.Skip(offset).Take(length).ToArray();
                byte[] sealedBytes = aead.Seal(k, n, a, buffer, offset, length);
                expect(same(sealedBytes, expected), "seal matches managed, length " + length + " offset " + offset);
                byte[] padded = new byte[offset + expected.Length + 3];
                Buffer.BlockCopy(expected, 0, padded, offset, expected.Length);
                expect(same(aead.Open(k, n, a, padded, offset, expected.Length), plain), "opens managed output at an offset");
                byte[] tampered = (byte[])expected.Clone();
                tampered[random.Next(tampered.Length)] ^= (byte)(1 << random.Next(8));
                expect(aead.Open(k, n, a, tampered, 0, tampered.Length) == null, "rejects a changed bit");
                if (a.Length > 0)
                {
                    byte[] otherAad = (byte[])a.Clone();
                    otherAad[random.Next(otherAad.Length)] ^= 1;
                    expect(aead.Open(k, n, otherAad, expected, 0, expected.Length) == null, "rejects changed associated data");
                }
                ++aeadCases;
            }
            else
            {
                byte[] k = unhex(f[1]), epoch = unhex(f[4]), packet = unhex(f[6]), expected = unhex(f[7]);
                int sender = int.Parse(f[2]), receiver = int.Parse(f[3]);
                ulong sequence = ulong.Parse(f[5]);
                expect(same(DirectPacket.Seal(CHACHA, k, sender, receiver, epoch, sequence, packet, 0, packet.Length), expected), "datagram matches managed");
                expect(same(DirectPacket.Open(CHACHA, k, sender, receiver, expected, expected.Length), packet), "opens managed datagram");
                expect(DirectPacket.Open(CHACHA, k, sender ^ 1, receiver, expected, expected.Length) == null, "rejects the wrong sender");
                ++datagramCases;
            }
        }
        expect(aeadCases > 0 && datagramCases > 0, "read the cases");

        // Bad input: the same contract as ManagedChaCha20Poly1305
        expect(aead.Open(key, nonce, aad, new byte[15], 0, 15) == null, "too short to hold a tag");
        expect(aead.Open(key, nonce, aad, new byte[40], 30, 20) == null, "range past the end");
        expect(aead.Open(key, nonce, null, aead.Seal(key, nonce, null, plaintext, 0, 0), 0, 16) != null, "empty packet, no associated data");
        expect(throws(() => aead.Seal(new byte[31], nonce, aad, plaintext, 0, 1)), "short key throws");
        expect(throws(() => aead.Seal(key, new byte[11], aad, plaintext, 0, 1)), "short nonce throws");
        expect(throws(() => aead.Seal(key, nonce, aad, plaintext, 5, plaintext.Length)), "range past the end throws");
        Console.WriteLine("  RFC 8439 vector, " + aeadCases + " AEAD and " + datagramCases + " datagram cases");
    }

    // Without the plugin an Apple player has no chacha20-poly1305 and authenticates instead
    static void missing()
    {
        expectManagedCipher(false);
        expect(DirectCipher.For(CHACHA) == null, "no chacha20-poly1305 without the plugin");
        expect(DirectPacket.SupportedCiphers.SequenceEqual(new[] { HMAC }), "offers hmac-sha256 only");
        expectMissingNoteOnce("the CryptoKit plugin did not load");
    }

    // A game that did not define BRAINCLOUD_DIRECT_CONNECT_ENCRYPTION is told so once
    static void none()
    {
        expectManagedCipher(false);
        expect(DirectCipher.For(CHACHA) == null, "no chacha20-poly1305 without the symbol");
        expectMissingNoteOnce("BRAINCLOUD_DIRECT_CONNECT_ENCRYPTION is not defined");
    }

    // The reason is given once, for the library to log, then never again
    static void expectMissingNoteOnce(string in_reason)
    {
        string missing = DirectCipher.ChaCha20Poly1305Missing;
        expect(missing != null && missing.Contains(in_reason), "why: " + missing);
        expect(DirectCipher.TakeChaCha20Poly1305MissingNote() == missing, "the note is given the first time");
        expect(DirectCipher.TakeChaCha20Poly1305MissingNote() == null, "and only once");
    }

    // The point of an Apple build: none of the library's own encryption is compiled in
    static void expectManagedCipher(bool in_compiled)
    {
        var names = typeof(DirectPacket).Assembly.GetTypes().Where(t => t.Namespace == "BrainCloud.Internal").Select(t => t.Name).ToList();
        foreach (string name in new[] { "ManagedChaCha20Poly1305", "ChaCha20Poly1305", "ChaCha20", "Poly1305" })
        {
            expect(names.Contains(name) == in_compiled, name + (in_compiled ? " is compiled in" : " is not compiled in"));
        }
    }

    // Each build compiles only one of the two implementations, so compare names
    static string implementation()
    {
        IDirectAead aead = DirectCipher.For(CHACHA);
        return aead == null ? "none" : aead.GetType().Name;
    }

    static int lengthFor(Random in_random, int in_i)
    {
        // Every length up to 300, then any up to the largest datagram's packet
        return in_i <= 300 ? in_i : in_random.Next(0, DirectPacket.MAX_DATAGRAM_LENGTH - DirectPacket.HEADER_LENGTH - DirectPacket.TAG_LENGTH + 1);
    }

    static bool throws(Action in_action)
    {
        try { in_action(); return false; }
        catch (ArgumentException) { return true; }
    }

    static byte[] bytes(Random in_random, int in_length)
    {
        byte[] result = new byte[in_length];
        in_random.NextBytes(result);
        return result;
    }

    static bool same(byte[] in_a, byte[] in_b)
    {
        return in_a != null && in_b != null && in_a.SequenceEqual(in_b);
    }

    static string hex(byte[] in_bytes)
    {
        if (in_bytes.Length == 0) return "-";
        var builder = new StringBuilder(in_bytes.Length * 2);
        foreach (byte b in in_bytes) builder.Append(b.ToString("x2"));
        return builder.ToString();
    }

    static byte[] unhex(string in_hex)
    {
        if (in_hex == "-") return new byte[0];
        byte[] result = new byte[in_hex.Length / 2];
        for (int i = 0; i < result.Length; ++i) result[i] = Convert.ToByte(in_hex.Substring(2 * i, 2), 16);
        return result;
    }
}
