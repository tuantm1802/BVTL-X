using System;

namespace Common.ICommon
{
    public interface ISecretProtector
    {
        /// <summary>
        /// Mã hóa chuỗi plaintext, trả về chuỗi có prefix "enc:v1:..." và version đã dùng.
        /// </summary>
        string Protect(string plaintext, out string keyVersion);

        /// <summary>
        /// Giải mã chuỗi đã mã hóa. keyVersion có thể null — tự nhận từ prefix.
        /// Throw FormatException nếu không có prefix; CryptographicException nếu MAC sai hoặc dữ liệu hỏng.
        /// </summary>
        string Unprotect(string ciphertext, string keyVersion);

        /// <summary>
        /// Che giấu secret để ghi log: null/rỗng/≤4 ký tự → "••••"; ngược lại → "••••" + 4 ký tự cuối.
        /// </summary>
        string Mask(string secret);

        /// <summary>
        /// Che token/password/Bearer/token=... trong chuỗi log/JSON.
        /// </summary>
        string RedactText(string input);

        /// <summary>
        /// Kiểm tra chuỗi có phải đã được Protect (bắt đầu bằng "enc:") hay chưa.
        /// </summary>
        bool IsProtected(string value);
    }
}
