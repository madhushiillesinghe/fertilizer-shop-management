using System;
using System.Security.Cryptography;

namespace FertilizerShop.Core
{
    /// <summary>Passwords are stored only as a salted PBKDF2 hash, never as text.</summary>
    static class Passwords
    {
        const int Rounds = 60000;
        public static string Hash(string password)
        {
            var salt = new byte[16];
            using (var r = RandomNumberGenerator.Create()) r.GetBytes(salt);
            return Convert.ToBase64String(salt) + ":" + Convert.ToBase64String(Derive(password, salt));
        }
        static byte[] Derive(string p, byte[] salt) { using (var d = new Rfc2898DeriveBytes(p, salt, Rounds)) return d.GetBytes(20); }
        public static bool Matches(string password, string stored)
        {
            string[] s = stored.Split(':');
            if (s.Length != 2) return false;
            byte[] want = Convert.FromBase64String(s[1]), got = Derive(password, Convert.FromBase64String(s[0]));
            int diff = 0;
            for (int i = 0; i < want.Length; i++) diff |= want[i] ^ got[i];
            return diff == 0;
        }
        public static string NewCode()
        {
            const string letters = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
            var b = new byte[12]; var c = new char[14]; int n = 0;
            using (var r = RandomNumberGenerator.Create()) r.GetBytes(b);
            for (int i = 0; i < 12; i++) { if (i == 4 || i == 8) c[n++] = '-'; c[n++] = letters[b[i] % letters.Length]; }
            return new string(c);
        }
    }
}
