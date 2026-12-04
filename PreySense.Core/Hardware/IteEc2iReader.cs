namespace PreySense.Core.Hardware;

/// <summary>
/// Access to an ITE embedded controller's internal XRAM through the Super I/O EC2I interface
/// (index/data ports 0x2E/0x2F or 0x4E/0x4F; EC2I registers 0x11 address high, 0x10 address low, 0x12 data).
/// Reads select an address and read the data register. The only write is <see cref="TryWriteFanTableByte"/>,
/// limited to the factory fan stage table.
/// Firmware code using the same interface is not synchronized with these reads, so callers should read twice and
/// compare. Port access goes through <see cref="PreySenseDriverBackend"/>, which allows only these ports.
/// </summary>
public sealed class IteEc2iReader
{
    private const byte SioChipIdHigh = 0x20, SioChipIdLow = 0x21;
    private const byte Ec2iAddressRegister = 0x2E, Ec2iDataRegister = 0x2F;
    private const byte XramAddressHigh = 0x11, XramAddressLow = 0x10, XramData = 0x12;

    private readonly PreySenseDriverBackend _backend;
    private readonly ushort _index, _data;

    private IteEc2iReader(PreySenseDriverBackend backend, ushort index, ushort data, ushort chipId)
    {
        _backend = backend;
        _index = index;
        _data = data;
        ChipId = chipId;
    }

    public ushort ChipId { get; }
    public ushort IndexPort => _index;

    /// <summary>Finds an ITE Super I/O (chip ID high byte 0x55, 0x82, 0x85 or 0x89) at 0x2E or 0x4E.</summary>
    public static IteEc2iReader? Detect(PreySenseDriverBackend backend)
    {
        foreach (var (index, data) in new (ushort, ushort)[] { (0x2E, 0x2F), (0x4E, 0x4F) })
        {
            if (!ReadSio(backend, index, data, SioChipIdHigh, out byte high) ||
                !ReadSio(backend, index, data, SioChipIdLow, out byte low))
                continue;
            ushort id = (ushort)(high << 8 | low);
            if (id is not (0x0000 or 0xFFFF) && high is 0x55 or 0x82 or 0x85 or 0x89)
                return new IteEc2iReader(backend, index, data, id);
        }
        return null;
    }

    /// <summary>Reads consecutive XRAM bytes. Returns false on the first failed port access.</summary>
    public bool TryRead(ushort start, byte[] buffer)
    {
        int lastHigh = -1;
        for (int i = 0; i < buffer.Length; i++)
        {
            ushort address = (ushort)(start + i);
            byte high = (byte)(address >> 8);
            if (high != lastHigh)
            {
                if (!SelectEc2i(XramAddressHigh) || !WriteSio(Ec2iDataRegister, high)) return false;
                lastHigh = high;
            }
            if (!SelectEc2i(XramAddressLow) || !WriteSio(Ec2iDataRegister, (byte)address) ||
                !SelectEc2i(XramData) || !ReadSio(_backend, _index, _data, Ec2iDataRegister, out buffer[i]))
                return false;
        }
        return true;
    }

    /// <summary>First and last XRAM address of the PHN16-73 factory fan stage table (12 records of 11 bytes).</summary>
    public const ushort FanTableStart = 0x0800, FanTableEnd = 0x0883;

    /// <summary>
    /// Writes one byte of the factory fan stage table and reads it back. Refuses any address outside
    /// <see cref="FanTableStart"/>..<see cref="FanTableEnd"/>; no other XRAM can be written through this class.
    /// </summary>
    public bool TryWriteFanTableByte(ushort address, byte value)
    {
        if (address is < FanTableStart or > FanTableEnd) return false;
        if (!SelectEc2i(XramAddressHigh) || !WriteSio(Ec2iDataRegister, (byte)(address >> 8)) ||
            !SelectEc2i(XramAddressLow) || !WriteSio(Ec2iDataRegister, (byte)address) ||
            !SelectEc2i(XramData) || !WriteSio(Ec2iDataRegister, value))
            return false;
        var check = new byte[1];
        return TryRead(address, check) && check[0] == value;
    }

    // Selects which EC2I register the next data-register access refers to.
    private bool SelectEc2i(byte register) => WriteSio(Ec2iAddressRegister, register);

    private bool WriteSio(byte sioRegister, byte value) =>
        _backend.WriteIoPortByte(_index, sioRegister) && _backend.WriteIoPortByte(_data, value);

    private static bool ReadSio(PreySenseDriverBackend backend, ushort index, ushort data, byte sioRegister, out byte value)
    {
        value = 0;
        return backend.WriteIoPortByte(index, sioRegister) && backend.ReadIoPortByte(data, out value);
    }
}
