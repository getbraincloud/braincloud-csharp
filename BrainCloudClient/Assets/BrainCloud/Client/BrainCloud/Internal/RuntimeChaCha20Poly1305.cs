// Copyright 2026 bitHeads, Inc. All Rights Reserved.
//----------------------------------------------------
// brainCloud client source code
//----------------------------------------------------

// BEGIN cipher selection: keep identical in DirectPacket.cs, ChaCha20Poly1305.cs, AppleChaCha20Poly1305.cs
// and RuntimeChaCha20Poly1305.cs (check_cryptokit.sh compares them).
#if BRAINCLOUD_DIRECT_CONNECT_ENCRYPTION
// Unity's Apple players (not the Editor): CryptoKit through the plugin. iOS and tvOS from Unity 2021.3, which builds Swift.
#if !UNITY_EDITOR && (((UNITY_IOS || UNITY_TVOS) && UNITY_2021_3_OR_NEWER) || UNITY_VISIONOS || UNITY_STANDALONE_OSX)
#define BRAINCLOUD_DIRECT_CONNECT_CRYPTOKIT
#endif
// .NET 8 or later (Godot, .NET): the runtime's own, which is CryptoKit on Apple platforms.
#if NET8_0_OR_GREATER
#define BRAINCLOUD_DIRECT_CONNECT_RUNTIME_CIPHER
#endif
// This library's own, as the fallback. Not in Apple builds whose runtime has the OS one, or when asked.
#if !(BRAINCLOUD_DIRECT_CONNECT_CRYPTOKIT || BRAINCLOUD_DIRECT_CONNECT_OS_ENCRYPTION_ONLY || (NET8_0_OR_GREATER && (GODOT_MACOS || MACOS)) || (NET9_0_OR_GREATER && (GODOT_IOS || IOS || TVOS || MACCATALYST)))
#define BRAINCLOUD_DIRECT_CONNECT_MANAGED_CIPHER
#endif
#endif
// END cipher selection

#if BRAINCLOUD_DIRECT_CONNECT_RUNTIME_CIPHER

namespace BrainCloud.Internal
{
    using System;
    using System.Security.Cryptography;
    // Not this library's ChaCha20Poly1305, which builds with the fallback also compile
    using SystemChaCha20Poly1305 = global::System.Security.Cryptography.ChaCha20Poly1305;

    /// <summary>
    /// ChaCha20-Poly1305 from the .NET runtime, which takes it from the operating system: CryptoKit on
    /// macOS (.NET 8) and on iOS, tvOS and Mac Catalyst 13 or later (.NET 9), the system's crypto library
    /// elsewhere. Not every platform has it (Windows 10, iOS on .NET 8); DirectCipher then falls back.
    /// Datagrams are identical to ManagedChaCha20Poly1305's.
    /// </summary>
#pragma warning disable CA1416 // Used only where IsSupported says the platform has it
    internal sealed class RuntimeChaCha20Poly1305 : IDirectAead
    {
        /// Whether this device's runtime has ChaCha20-Poly1305. Never throws.
        public static bool IsAvailable()
        {
            try
            {
                return SystemChaCha20Poly1305.IsSupported;
            }
            catch (Exception)
            {
                return false;
            }
        }

        public byte[] Seal(byte[] in_key, byte[] in_nonce, byte[] in_aad, byte[] in_plaintext, int in_offset, int in_length)
        {
            checkKeyAndNonce(in_key, in_nonce);
            if (in_plaintext == null || in_offset < 0 || in_length < 0 || in_length > in_plaintext.Length - in_offset) throw new ArgumentException("bad plaintext range");
            byte[] output = new byte[in_length + DirectPacket.TAG_LENGTH];
            using (var cipher = new SystemChaCha20Poly1305(in_key))
            {
                cipher.Encrypt(in_nonce, new ReadOnlySpan<byte>(in_plaintext, in_offset, in_length),
                               new Span<byte>(output, 0, in_length), new Span<byte>(output, in_length, DirectPacket.TAG_LENGTH), in_aad);
            }
            return output;
        }

        public byte[] Open(byte[] in_key, byte[] in_nonce, byte[] in_aad, byte[] in_sealed, int in_offset, int in_length)
        {
            checkKeyAndNonce(in_key, in_nonce);
            if (in_sealed == null || in_offset < 0 || in_length < DirectPacket.TAG_LENGTH || in_length > in_sealed.Length - in_offset) return null;
            int textLength = in_length - DirectPacket.TAG_LENGTH;
            byte[] output = new byte[textLength];
            try
            {
                using (var cipher = new SystemChaCha20Poly1305(in_key))
                {
                    cipher.Decrypt(in_nonce, new ReadOnlySpan<byte>(in_sealed, in_offset, textLength),
                                   new ReadOnlySpan<byte>(in_sealed, in_offset + textLength, DirectPacket.TAG_LENGTH), output, in_aad);
                }
                return output;
            }
            catch (CryptographicException)
            {
                // The tag does not match (AuthenticationTagMismatchException)
                return null;
            }
        }

        private static void checkKeyAndNonce(byte[] in_key, byte[] in_nonce)
        {
            if (in_key == null || in_key.Length != DirectPacket.KEY_LENGTH) throw new ArgumentException("the key must be 32 bytes");
            if (in_nonce == null || in_nonce.Length != DirectPacket.NONCE_LENGTH) throw new ArgumentException("the nonce must be 12 bytes");
        }
    }
#pragma warning restore CA1416
}

#endif
