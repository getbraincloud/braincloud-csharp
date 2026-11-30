// Copyright 2026 bitHeads, Inc. All Rights Reserved.
//----------------------------------------------------
// brainCloud client source code
//----------------------------------------------------

// ChaCha20-Poly1305 (RFC 8439) from CryptoKit for direct connect (AppleChaCha20Poly1305.cs), so an
// Apple game's only encryption is the operating system's. Also built into
// Plugins/macOS/BrainCloudDirectCrypto.bundle by autobuild/build_cryptokit_bundle.sh.
import Foundation
#if canImport(CryptoKit)
import CryptoKit
#endif

private let KEY_LENGTH = 32
private let NONCE_LENGTH = 12
private let TAG_LENGTH = 16

/// 1 if this OS provides ChaCha20-Poly1305, otherwise 0.
@_cdecl("bc_direct_chacha20poly1305_available")
public func bc_direct_chacha20poly1305_available() -> Int32 {
#if canImport(CryptoKit)
    if #available(iOS 13.0, macOS 10.15, tvOS 13.0, *) { return 1 }
#endif
    return 0
}

/// Seals length bytes of input from offset into output: the ciphertext, then the 16-byte tag.
/// Returns 0, -1 if unavailable, -2 for bad arguments, -3 on any other failure.
@_cdecl("bc_direct_chacha20poly1305_seal")
public func bc_direct_chacha20poly1305_seal(_ key: UnsafePointer<UInt8>, _ nonce: UnsafePointer<UInt8>,
                                            _ aad: UnsafePointer<UInt8>?, _ aadLength: Int32,
                                            _ input: UnsafePointer<UInt8>?, _ offset: Int32, _ length: Int32,
                                            _ output: UnsafeMutablePointer<UInt8>) -> Int32 {
#if canImport(CryptoKit)
    if #available(iOS 13.0, macOS 10.15, tvOS 13.0, *) {
        if aadLength < 0 || offset < 0 || length < 0 || (length > 0 && input == nil) || (aadLength > 0 && aad == nil) { return -2 }
        do {
            let symmetricKey = SymmetricKey(data: UnsafeBufferPointer(start: key, count: KEY_LENGTH))
            let chachaNonce = try ChaChaPoly.Nonce(data: UnsafeBufferPointer(start: nonce, count: NONCE_LENGTH))
            let message = length > 0 ? Data(bytes: input! + Int(offset), count: Int(length)) : Data()
            let associated = aadLength > 0 ? Data(bytes: aad!, count: Int(aadLength)) : Data()
            let box = try ChaChaPoly.seal(message, using: symmetricKey, nonce: chachaNonce, authenticating: associated)
            box.ciphertext.copyBytes(to: output, count: Int(length))
            box.tag.copyBytes(to: output + Int(length), count: TAG_LENGTH)
            return 0
        } catch {
            return -3
        }
    }
#endif
    return -1
}

/// Opens length bytes of input from offset (ciphertext, then tag) into output (length - 16 bytes).
/// Returns 0, 1 if the tag does not match, or a negative error as for seal.
@_cdecl("bc_direct_chacha20poly1305_open")
public func bc_direct_chacha20poly1305_open(_ key: UnsafePointer<UInt8>, _ nonce: UnsafePointer<UInt8>,
                                            _ aad: UnsafePointer<UInt8>?, _ aadLength: Int32,
                                            _ input: UnsafePointer<UInt8>, _ offset: Int32, _ length: Int32,
                                            _ output: UnsafeMutablePointer<UInt8>?) -> Int32 {
#if canImport(CryptoKit)
    if #available(iOS 13.0, macOS 10.15, tvOS 13.0, *) {
        if aadLength < 0 || offset < 0 || length < TAG_LENGTH || (aadLength > 0 && aad == nil) { return -2 }
        let textLength = Int(length) - TAG_LENGTH
        if textLength > 0 && output == nil { return -2 }
        do {
            let symmetricKey = SymmetricKey(data: UnsafeBufferPointer(start: key, count: KEY_LENGTH))
            let chachaNonce = try ChaChaPoly.Nonce(data: UnsafeBufferPointer(start: nonce, count: NONCE_LENGTH))
            let start = input + Int(offset)
            let box = try ChaChaPoly.SealedBox(nonce: chachaNonce,
                                               ciphertext: Data(bytes: start, count: textLength),
                                               tag: Data(bytes: start + textLength, count: TAG_LENGTH))
            let associated = aadLength > 0 ? Data(bytes: aad!, count: Int(aadLength)) : Data()
            let opened = try ChaChaPoly.open(box, using: symmetricKey, authenticating: associated)
            if textLength > 0 { opened.copyBytes(to: output!, count: textLength) }
            return 0
        } catch CryptoKitError.authenticationFailure {
            return 1
        } catch {
            return -3
        }
    }
#endif
    return -1
}
