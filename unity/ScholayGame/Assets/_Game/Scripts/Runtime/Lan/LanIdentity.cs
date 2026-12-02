using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace ScholayGame
{
    // Seat/skill IDs are fingerprints. Only the persistent local private key can reclaim an offline seat.
    internal static class LanIdentity
    {
        static RSACryptoServiceProvider key;
        static string fingerprint, publicKey;
        internal static string Id { get { Ensure(); return fingerprint; } }
        internal static string PublicKey { get { Ensure(); return publicKey; } }
        static void Ensure()
        {
            if (key != null) return;
            string dir = LanProgress.DataPath;
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir,"lan-identity.key");
            var loaded = new RSACryptoServiceProvider(2048) { PersistKeyInCsp = false };
            try
            {
                if (!File.Exists(path))
                {
                    string tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    try
                    {
                        File.WriteAllBytes(tmp,loaded.ExportCspBlob(true));
                        try { File.Move(tmp,path); } catch (IOException) when (File.Exists(path)) { }
                    }
                    finally { if (File.Exists(tmp)) File.Delete(tmp); }
                }
                loaded.ImportCspBlob(File.ReadAllBytes(path));
                byte[] pub = loaded.ExportCspBlob(false);
                publicKey = Convert.ToBase64String(pub);
                fingerprint = Hash(pub);
                key = loaded;
            }
            catch { loaded.Dispose(); throw; }
        }

        static string Hash(byte[] publicBlob)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(publicBlob)).Replace("-","").ToLowerInvariant();
        }
        internal static bool Identify(string encoded, out string id)
        {
            id = null;
            if (string.IsNullOrEmpty(encoded) || encoded.Length > 400) return false;
            try
            {
                byte[] blob = Convert.FromBase64String(encoded);
                if (blob.Length != 276 || blob[0] != 6) return false;
                id = Hash(blob); return true;
            }
            catch (FormatException) { return false; }
        }
        internal static string Challenge()
        {
            byte[] salt = new byte[32];
            using var random = RandomNumberGenerator.Create(); random.GetBytes(salt);
            return Convert.ToBase64String(salt);
        }
        static byte[] Transcript(string nonce) => Encoding.ASCII.GetBytes("Scholay LAN seat verification v1\n" + nonce);
        internal static string Sign(string nonce)
        {
            Ensure();
            return Convert.ToBase64String(key.SignData(Transcript(nonce),HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1));
        }
        internal static bool Verify(string pub, string nonce, string proof)
        {
            if (string.IsNullOrEmpty(proof) || proof.Length > 380) return false;
            try
            {
                using var verifier = new RSACryptoServiceProvider { PersistKeyInCsp=false };
                verifier.ImportCspBlob(Convert.FromBase64String(pub));
                return verifier.VerifyData(Transcript(nonce),Convert.FromBase64String(proof),HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
            }
            catch (Exception e) when (e is FormatException || e is CryptographicException || e is ArgumentException) { return false; }
        }

        // Keep portable game rewards separate from the connection challenge/response signatures.
        static byte[] SkillTranscript(string record) => Encoding.UTF8.GetBytes("Scholay skill record v1\n" + record);
        internal static string SignSkill(string record)
        {
            Ensure();
            return Convert.ToBase64String(key.SignData(SkillTranscript(record), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
        }
        internal static bool VerifySkill(string pub, string record, string signature)
        {
            if (!Identify(pub, out _) || string.IsNullOrEmpty(signature) || signature.Length > 380) return false;
            try
            {
                using var verifier = new RSACryptoServiceProvider { PersistKeyInCsp = false };
                verifier.ImportCspBlob(Convert.FromBase64String(pub));
                return verifier.VerifyData(SkillTranscript(record), Convert.FromBase64String(signature),
                    HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            }
            catch (Exception e) when (e is FormatException || e is CryptographicException || e is ArgumentException) { return false; }
        }
    }
}
