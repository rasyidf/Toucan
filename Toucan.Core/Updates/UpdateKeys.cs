using System.Security.Cryptography;

namespace Toucan.Core.Updates;

internal static class UpdateKeys
{
    private const string ResourceName = "Toucan.Core.Updates.update-public.pem";

    internal static bool VerifyChecksumSignature(ReadOnlySpan<byte> checksums, ReadOnlySpan<byte> signature)
    {
        using var stream = typeof(UpdateKeys).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException("The Toucan update public key is missing.");
        using var reader = new StreamReader(stream);
        using var key = ECDsa.Create();
        key.ImportFromPem(reader.ReadToEnd());
        return key.VerifyData(checksums, signature, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
    }
}
