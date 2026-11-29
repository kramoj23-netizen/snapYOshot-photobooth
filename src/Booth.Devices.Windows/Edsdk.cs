using System.Runtime.InteropServices;

namespace Booth.Devices.Windows;

/// <summary>
/// The parts of Canon's EDSDK this app uses, declared from Canon's public EDSDK headers.
/// The SDK itself is NOT included: download it from Canon's developer programme (free, registration required)
/// and copy EDSDK.dll and EdsImage.dll (64-bit) next to snapYOshot.exe.
///
/// UNTESTED: written without the SDK or a camera. Before trusting it, compare every declaration below with
/// EDSDK.h / EDSDKTypes.h / EDSDKErrors.h from the SDK version you download, especially
/// <see cref="EdsDirectoryItemInfo"/> (its Size field is 64-bit in SDK 13.x and later, 32-bit in older SDKs).
/// </summary>
internal static class Edsdk
{
    private const string Dll = "EDSDK.dll";

    // Errors
    public const uint EDS_ERR_OK = 0x00000000;
    public const uint EDS_ERR_DEVICE_BUSY = 0x00000081;
    public const uint EDS_ERR_OBJECT_NOTREADY = 0x0000A102;

    // Object events
    public const uint ObjectEvent_All = 0x00000200;
    public const uint ObjectEvent_DirItemRequestTransfer = 0x00000208;

    // State events
    public const uint StateEvent_All = 0x00000300;
    public const uint StateEvent_Shutdown = 0x00000301;
    public const uint StateEvent_WillSoonShutDown = 0x00000303;

    // Properties
    public const uint PropID_SaveTo = 0x0000000B;
    public const uint SaveTo_Host = 2;
    public const uint PropID_Evf_OutputDevice = 0x00000500;
    public const uint PropID_Evf_Mode = 0x00000501;
    public const uint EvfOutputDevice_TFT = 1;
    public const uint EvfOutputDevice_PC = 2;

    // Commands
    public const uint CameraCommand_TakePicture = 0x00000000;
    public const uint CameraCommand_ExtendShutDownTimer = 0x00000001;
    public const uint CameraCommand_PressShutterButton = 0x00000004;
    public const int ShutterButton_OFF = 0x00000000;
    public const int ShutterButton_Completely = 0x00000003;
    public const int ShutterButton_Completely_NonAF = 0x00010003;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
    public struct EdsDeviceInfo
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szPortName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szDeviceDescription;
        public uint DeviceSubType;
        public uint reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct EdsCapacity
    {
        public int NumberOfFreeClusters;
        public int BytesPerSector;
        public int Reset;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
    public struct EdsDirectoryItemInfo
    {
        public ulong Size; // EdsUInt64 in SDK 13.x+. Change to uint for older SDKs.
        public int isFolder;
        public uint GroupID;
        public uint Option;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szFileName;
        public uint format;
        public uint dateTime;
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    public delegate uint EdsObjectEventHandler(uint inEvent, IntPtr inRef, IntPtr inContext);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    public delegate uint EdsStateEventHandler(uint inEvent, uint inParameter, IntPtr inContext);

    [DllImport(Dll)] public static extern uint EdsInitializeSDK();
    [DllImport(Dll)] public static extern uint EdsTerminateSDK();
    [DllImport(Dll)] public static extern uint EdsRelease(IntPtr inRef);
    [DllImport(Dll)] public static extern uint EdsGetCameraList(out IntPtr outCameraListRef);
    [DllImport(Dll)] public static extern uint EdsGetChildCount(IntPtr inRef, out int outCount);
    [DllImport(Dll)] public static extern uint EdsGetChildAtIndex(IntPtr inRef, int inIndex, out IntPtr outRef);
    [DllImport(Dll)] public static extern uint EdsGetDeviceInfo(IntPtr inCameraRef, out EdsDeviceInfo outDeviceInfo);
    [DllImport(Dll)] public static extern uint EdsOpenSession(IntPtr inCameraRef);
    [DllImport(Dll)] public static extern uint EdsCloseSession(IntPtr inCameraRef);
    [DllImport(Dll)] public static extern uint EdsSetObjectEventHandler(IntPtr inCameraRef, uint inEvent, EdsObjectEventHandler? inHandler, IntPtr inContext);
    [DllImport(Dll)] public static extern uint EdsSetCameraStateEventHandler(IntPtr inCameraRef, uint inEvent, EdsStateEventHandler? inHandler, IntPtr inContext);
    [DllImport(Dll)] public static extern uint EdsSetPropertyData(IntPtr inRef, uint inPropertyID, int inParam, int inPropertySize, ref uint inPropertyData);
    [DllImport(Dll)] public static extern uint EdsGetPropertyData(IntPtr inRef, uint inPropertyID, int inParam, int inPropertySize, out uint outPropertyData);
    [DllImport(Dll)] public static extern uint EdsSetCapacity(IntPtr inCameraRef, EdsCapacity inCapacity);
    [DllImport(Dll)] public static extern uint EdsSendCommand(IntPtr inCameraRef, uint inCommand, int inParam);
    [DllImport(Dll)] public static extern uint EdsGetDirectoryItemInfo(IntPtr inDirItemRef, out EdsDirectoryItemInfo outDirItemInfo);
    [DllImport(Dll)] public static extern uint EdsCreateMemoryStream(ulong inBufferSize, out IntPtr outStream);
    [DllImport(Dll)] public static extern uint EdsDownload(IntPtr inDirItemRef, ulong inReadSize, IntPtr outStream);
    [DllImport(Dll)] public static extern uint EdsDownloadComplete(IntPtr inDirItemRef);
    [DllImport(Dll)] public static extern uint EdsGetPointer(IntPtr inStreamRef, out IntPtr outPointer);
    [DllImport(Dll)] public static extern uint EdsGetLength(IntPtr inStreamRef, out ulong outLength);
    [DllImport(Dll)] public static extern uint EdsCreateEvfImageRef(IntPtr inStreamRef, out IntPtr outEvfImageRef);
    [DllImport(Dll)] public static extern uint EdsDownloadEvfImage(IntPtr inCameraRef, IntPtr inEvfImageRef);

    public static void Check(uint err, string what)
    {
        if (err != EDS_ERR_OK) throw new IOException($"Canon camera: {what} failed (EDSDK error 0x{err:X8}).");
    }

    /// <summary>Copies an EDSDK memory stream into a managed array.</summary>
    public static byte[] ReadStream(IntPtr stream)
    {
        Check(EdsGetLength(stream, out var length), "reading the image size");
        Check(EdsGetPointer(stream, out var ptr), "reading the image");
        var bytes = new byte[checked((int)length)];
        Marshal.Copy(ptr, bytes, 0, bytes.Length);
        return bytes;
    }
}
