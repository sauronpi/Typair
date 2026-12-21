using System;

namespace Typair.Models;

public sealed record PairedDevice(Guid DeviceId, string DeviceName, DateTimeOffset CreatedAt, DateTimeOffset LastUsedAt);
