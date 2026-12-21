using System;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace Typair.Services;

public sealed class PairingCodeService(TimeProvider clock)
{
    private readonly Lock _gate = new();
    private string? _code;
    private long _issuedAt;

    public string Generate()
    {
        lock (_gate)
        {
            _code = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
            _issuedAt = clock.GetTimestamp();
            return _code;
        }
    }

    public bool TryConsume(string? code)
    {
        lock (_gate)
        {
            if (_code is null || code is null || code.Length != _code.Length)
                return false;
            if (clock.GetElapsedTime(_issuedAt) >= TimeSpan.FromMinutes(3))
            {
                _code = null;
                return false;
            }
            if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(_code), Encoding.UTF8.GetBytes(code)))
                return false;

            _code = null;
            return true;
        }
    }

    public void Cancel()
    {
        lock (_gate)
            _code = null;
    }
}
