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

#if BRAINCLOUD_DIRECT_CONNECT_CRYPTOKIT

namespace BrainCloud.Internal
{
    using System;
    using System.Runtime.InteropServices;

    /// <summary>
    /// ChaCha20-Poly1305 from CryptoKit (Plugins/iOS/BrainCloudDirectCrypto.swift), so an Apple game's
    /// only encryption is the operating system's. Needs iOS or tvOS 13, or macOS 10.15; older devices
    /// have no chacha20-poly1305. Datagrams are identical to ManagedChaCha20Poly1305's.
    /// </summary>
    internal sealed class AppleChaCha20Poly1305 : IDirectAead
    {
#if UNITY_STANDALONE_OSX
        private const string LIBRARY = "BrainCloudDirectCrypto";
#else
        private const string LIBRARY = "__Internal";
#endif

        [DllImport(LIBRARY)]
        private static extern int bc_direct_chacha20poly1305_available();

        [DllImport(LIBRARY)]
        private static extern int bc_direct_chacha20poly1305_seal(byte[] in_key, byte[] in_nonce, byte[] in_aad, int in_aadLength,
                                                                  byte[] in_input, int in_offset, int in_length, byte[] out_output);

        [DllImport(LIBRARY)]
        private static extern int bc_direct_chacha20poly1305_open(byte[] in_key, byte[] in_nonce, byte[] in_aad, int in_aadLength,
                                                                  byte[] in_input, int in_offset, int in_length, byte[] out_output);

        private static readonly byte[] NO_AAD = new byte[0];

        /// Whether this device's CryptoKit has ChaCha20-Poly1305, and if not, why not. Never throws.
        public static bool IsAvailable(out string out_missing)
        {
            try
            {
                if (bc_direct_chacha20poly1305_available() == 1)
                {
                    out_missing = null;
                    return true;
                }
                out_missing = "this OS version has no CryptoKit ChaCha20-Poly1305 (it needs iOS or tvOS 13, or macOS 10.15)";
                return false;
            }
            catch (Exception e)
            {
                // The plugin is missing or would not load, e.g. a bundle signed by another team
                out_missing = "the CryptoKit plugin did not load (" + e.GetType().Name + ": " + e.Message + ")";
                return false;
            }
        }

        public byte[] Seal(byte[] in_key, byte[] in_nonce, byte[] in_aad, byte[] in_plaintext, int in_offset, int in_length)
        {
            checkKeyAndNonce(in_key, in_nonce);
            if (in_plaintext == null || in_offset < 0 || in_length < 0 || in_length > in_plaintext.Length - in_offset) throw new ArgumentException("bad plaintext range");
            byte[] aad = in_aad ?? NO_AAD;
            byte[] output = new byte[in_length + DirectPacket.TAG_LENGTH];
            int result = bc_direct_chacha20poly1305_seal(in_key, in_nonce, aad, aad.Length, in_plaintext, in_offset, in_length, output);
            if (result != 0) throw new InvalidOperationException("CryptoKit seal failed: " + result);
            return output;
        }

        public byte[] Open(byte[] in_key, byte[] in_nonce, byte[] in_aad, byte[] in_sealed, int in_offset, int in_length)
        {
            checkKeyAndNonce(in_key, in_nonce);
            if (in_sealed == null || in_offset < 0 || in_length < DirectPacket.TAG_LENGTH || in_length > in_sealed.Length - in_offset) return null;
            byte[] aad = in_aad ?? NO_AAD;
            byte[] output = new byte[in_length - DirectPacket.TAG_LENGTH];
            return bc_direct_chacha20poly1305_open(in_key, in_nonce, aad, aad.Length, in_sealed, in_offset, in_length, output) == 0 ? output : null;
        }

        private static void checkKeyAndNonce(byte[] in_key, byte[] in_nonce)
        {
            if (in_key == null || in_key.Length != DirectPacket.KEY_LENGTH) throw new ArgumentException("the key must be 32 bytes");
            if (in_nonce == null || in_nonce.Length != DirectPacket.NONCE_LENGTH) throw new ArgumentException("the nonce must be 12 bytes");
        }
    }
}

#endif
