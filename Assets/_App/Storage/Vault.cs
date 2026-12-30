using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace PhysioVR.Storage
{
    /// <summary>
    /// Passphrase encryption for one small file: PBKDF2-HMAC-SHA256, AES-256-CBC, then HMAC-SHA256 over everything before it.
    /// Layout: "PVRP", version (1 byte), iterations (int32, little endian), salt (16), IV (16), ciphertext, MAC (32).
    /// AesGcm does not exist in Unity's Mono.
    /// </summary>
    sealed class Vault
    {
        const int Iterations = 600000, MaxIterations = 10000000;
        const int SaltAt = 9, SaltSize = 16, HeaderSize = SaltAt + SaltSize, IvSize = 16, BlockSize = 16, MacSize = 32;

        readonly byte[] header, encryptionKey, macKey; // kept so that saving does not repeat the slow derivation

        Vault(byte[] header, string passphrase, int iterations)
        {
            this.header = header;
            var salt = new byte[SaltSize];
            Array.Copy(header, SaltAt, salt, 0, SaltSize);
            byte[] password = Encoding.UTF8.GetBytes(passphrase), derived = new byte[64];
            int status = BCryptDeriveKeyPBKDF2(HmacSha256, password, password.Length, salt, salt.Length,
                (ulong)iterations, derived, derived.Length, 0);
            if (status != 0) throw new CryptographicException("Windows could not derive the key (0x" + status.ToString("X8") + ").");
            encryptionKey = derived.Take(32).ToArray();
            macKey = derived.Skip(32).ToArray();
            Array.Clear(password, 0, password.Length);
            Array.Clear(derived, 0, derived.Length);
        }

        // Windows' own PBKDF2. Rfc2898DeriveBytes gives the same bytes but took about 8 seconds in Unity's Mono.
        static readonly IntPtr HmacSha256 = new IntPtr(0xB1); // BCRYPT_HMAC_SHA256_ALG_HANDLE, Windows 10 and later

        [DllImport("bcrypt.dll", ExactSpelling = true)]
        static extern int BCryptDeriveKeyPBKDF2(IntPtr algorithm, byte[] password, int passwordSize, byte[] salt, int saltSize,
            ulong iterations, [Out] byte[] derived, int derivedSize, int flags);

        public static Vault Create(string passphrase)
        {
            var header = new byte[HeaderSize];
            header[0] = (byte)'P'; header[1] = (byte)'V'; header[2] = (byte)'R'; header[3] = (byte)'P';
            header[4] = 1;
            for (int i = 0; i < 4; i++) header[5 + i] = (byte)(Iterations >> (8 * i));
            Random(SaltSize).CopyTo(header, SaltAt);
            return new Vault(header, passphrase, Iterations);
        }

        /// <exception cref="WrongPassphraseException">Wrong passphrase or changed file; the two cannot be told apart.</exception>
        /// <exception cref="InvalidDataException">Not a registry file, or cut short.</exception>
        public static Vault Open(byte[] file, string passphrase, out byte[] plain)
        {
            int cipherSize = file.Length - HeaderSize - IvSize - MacSize;
            if (cipherSize < BlockSize || cipherSize % BlockSize != 0 ||
                file[0] != 'P' || file[1] != 'V' || file[2] != 'R' || file[3] != 'P')
                throw new InvalidDataException("The patient file is damaged.");
            if (file[4] != 1) throw new InvalidDataException("The patient file was made by another version of the app.");
            int iterations = file[5] | file[6] << 8 | file[7] << 16 | file[8] << 24;
            // The count is read before the MAC can be checked, so limit it: a changed file must not hang the app.
            if (iterations < Iterations || iterations > MaxIterations) throw new InvalidDataException("The patient file is damaged.");

            var header = new byte[HeaderSize];
            Array.Copy(file, header, HeaderSize);
            var vault = new Vault(header, passphrase ?? "", iterations);
            using (var hmac = new HMACSHA256(vault.macKey))
            {
                byte[] expected = hmac.ComputeHash(file, 0, file.Length - MacSize);
                if (!CryptographicOperations.FixedTimeEquals(expected, new ReadOnlySpan<byte>(file, file.Length - MacSize, MacSize)))
                    throw new WrongPassphraseException();
            }
            var iv = new byte[IvSize];
            Array.Copy(file, HeaderSize, iv, 0, IvSize);
            using (Aes aes = vault.NewAes(iv))
            using (ICryptoTransform decryptor = aes.CreateDecryptor())
                plain = decryptor.TransformFinalBlock(file, HeaderSize + IvSize, cipherSize);
            return vault;
        }

        public byte[] Seal(byte[] plain)
        {
            byte[] iv = Random(IvSize), cipher;
            using (Aes aes = NewAes(iv))
            using (ICryptoTransform encryptor = aes.CreateEncryptor())
                cipher = encryptor.TransformFinalBlock(plain, 0, plain.Length);

            var file = new byte[HeaderSize + IvSize + cipher.Length + MacSize];
            header.CopyTo(file, 0);
            iv.CopyTo(file, HeaderSize);
            cipher.CopyTo(file, HeaderSize + IvSize);
            using (var hmac = new HMACSHA256(macKey))
                hmac.ComputeHash(file, 0, file.Length - MacSize).CopyTo(file, file.Length - MacSize);
            return file;
        }

        Aes NewAes(byte[] iv)
        {
            Aes aes = Aes.Create();
            aes.KeySize = 256;
            aes.Mode = CipherMode.CBC;
            aes.Padding = PaddingMode.PKCS7;
            aes.Key = encryptionKey;
            aes.IV = iv;
            return aes;
        }

        public static byte[] Random(int count)
        {
            var bytes = new byte[count];
            using (RandomNumberGenerator random = RandomNumberGenerator.Create()) random.GetBytes(bytes);
            return bytes;
        }
    }
}
