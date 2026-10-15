using System;

namespace ModernSvn.Core
{
    public sealed class SvnAuthentication
    {
        public string UserName { get; }
        internal string Password { get; }
        public SvnAuthentication(string userName, string password)
        {
            if (string.IsNullOrWhiteSpace(userName) || userName.IndexOfAny(new[] { '\r', '\n', '\0' }) >= 0)
                throw new ArgumentException("请输入有效用户名。");
            if (password == null || password.Length > 4096 || password.IndexOfAny(new[] { '\r', '\n', '\0' }) >= 0)
                throw new ArgumentException("密码不能包含换行或 NUL，长度不能超过 4096。");
            UserName = userName; Password = password;
        }
        internal string Redact(string text) => string.IsNullOrEmpty(Password) ? text : text.Replace(Password, "[REDACTED]");
    }
}
