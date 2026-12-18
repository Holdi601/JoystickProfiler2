using System.Runtime.InteropServices;

namespace JoyPro.Ffb.Core.Output;

/// <summary>How far the game's own trim and autopilot move the stick now, told to JoyPro's virtual joystick.</summary>
/// <remarks>
/// With force feedback the stick goes where the game's trim or autopilot wants it. The game already flies that, so the
/// movement must not come back as the player's input. The force feedback process writes the stick's current centre here;
/// the forwarder (JoyPro.VJoy) takes it out of the axis it sends to the game: hands off = neutral, a push by hand = that
/// push. A named, session-local block of 64 bytes; written with a sequence number (odd = being written), read without a
/// lock. It is valid until a point in time that the writer renews, so a stopped or killed writer ends the correction.
/// Both processes compile this file (JoyPro.VJoy links it); own P/Invoke, because opening a block that is not there must
/// not throw or allocate in the forwarder's loop.
/// </remarks>
public sealed unsafe class StickCentreShare : IDisposable
{
    public const string Stick = "Stick";
    public const string Pedals = "Pedals";

    /// <summary>Tests give their blocks names of their own.</summary>
    public const string PrefixVariable = "JOYPRO_STICK_CENTRE";

    private const int Size = 64;
    private const int Magic = 0x4A504331; // "JPC1"
    private const uint PageReadWrite = 0x04;
    private const uint FileMapRead = 0x04;
    private const uint FileMapWrite = 0x02;

    // The block: magic, sequence, device guid, x, y, hold, valid until (Environment.TickCount64).
    private struct Block
    {
        public int Magic;
        public int Sequence;
        public Guid Device;
        public double X;
        public double Y;
        public double Hold;
        public long ValidUntil;
    }

    private readonly string _name;
    private IntPtr _handle;
    private Block* _block;

    /// <param name="which"><see cref="Stick"/> or <see cref="Pedals"/>.</param>
    public StickCentreShare(string which)
    {
        var prefix = Environment.GetEnvironmentVariable(PrefixVariable);
        _name = "Local\\" + (string.IsNullOrWhiteSpace(prefix) ? "JoyPro2.StickCentre" : prefix.Trim()) + "." + which;
    }

    /// <summary>Writer: the centre for the next <paramref name="seconds"/>. <paramref name="hold"/> = how far the stick may
    /// lag behind (0..0.5 of the travel) without counting as the player's hand.</summary>
    public void Write(Guid device, double x, double y, double hold, double seconds)
    {
        if (_block is null && !Create())
            return;
        var next = _block->Sequence | 1;
        Volatile.Write(ref _block->Sequence, next);
        Thread.MemoryBarrier();
        _block->Magic = Magic;
        _block->Device = device;
        _block->X = x;
        _block->Y = y;
        _block->Hold = hold;
        _block->ValidUntil = Environment.TickCount64 + (long)(seconds * 1000);
        Thread.MemoryBarrier();
        Volatile.Write(ref _block->Sequence, next + 1);
    }

    /// <summary>Writer: no correction any more.</summary>
    public void Clear()
    {
        if (_block is not null)
            Write(Guid.Empty, 0, 0, 0, -1);
    }

    /// <summary>Reader: connects to the writer's block; false while there is none. Cheap, never throws.</summary>
    public bool Open()
    {
        if (_block is not null)
            return true;
        _handle = OpenFileMappingW(FileMapRead, false, _name);
        return _handle != IntPtr.Zero && Map(FileMapRead);
    }

    /// <summary>Reader: the current centre; false when there is none (no writer, or its time is over).</summary>
    public bool TryRead(out Guid device, out double x, out double y, out double hold)
    {
        (device, x, y, hold) = (Guid.Empty, 0, 0, 0);
        if (_block is null)
            return false;
        for (var attempt = 0; attempt < 4; attempt++)
        {
            var before = Volatile.Read(ref _block->Sequence);
            if ((before & 1) != 0)
                continue;
            Thread.MemoryBarrier();
            var copy = *_block;
            Thread.MemoryBarrier();
            if (Volatile.Read(ref _block->Sequence) != before)
                continue;
            if (copy.Magic != Magic || copy.ValidUntil < Environment.TickCount64)
                return false;
            (device, x, y, hold) = (copy.Device, copy.X, copy.Y, copy.Hold);
            return true;
        }

        return false;
    }

    /// <summary>The position the game gets: the stick's position without the centre; small distances count as none.</summary>
    /// <param name="position">-1..1</param>
    public static double Correct(double position, double centre, double hold)
    {
        var moved = position - centre;
        hold = Math.Clamp(hold, 0, 0.5);
        var size = Math.Abs(moved);
        if (size <= hold)
            return 0;
        return Math.Clamp(Math.Sign(moved) * (size - hold) / (1 - hold), -1, 1);
    }

    public void Dispose()
    {
        if (_block is not null)
            UnmapViewOfFile((IntPtr)_block);
        _block = null;
        if (_handle != IntPtr.Zero)
            CloseHandle(_handle);
        _handle = IntPtr.Zero;
    }

    private bool Create()
    {
        _handle = CreateFileMappingW(new IntPtr(-1), IntPtr.Zero, PageReadWrite, 0, Size, _name);
        return _handle != IntPtr.Zero && Map(FileMapRead | FileMapWrite);
    }

    private bool Map(uint access)
    {
        _block = (Block*)MapViewOfFile(_handle, access, 0, 0, (UIntPtr)Size);
        if (_block is not null)
            return true;
        CloseHandle(_handle);
        _handle = IntPtr.Zero;
        return false;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateFileMappingW(IntPtr file, IntPtr security, uint protect, uint sizeHigh, uint sizeLow, string name);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr OpenFileMappingW(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, string name);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr MapViewOfFile(IntPtr mapping, uint access, uint offsetHigh, uint offsetLow, UIntPtr size);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnmapViewOfFile(IntPtr address);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);
}
