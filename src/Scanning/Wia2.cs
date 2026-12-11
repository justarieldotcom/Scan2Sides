using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

// Native WIA 2.0 access (IWiaDevMgr2 / IWiaItem2 / IWiaTransfer).
//
// Why this exists: the WIA Automation library (wiaaut.dll) can only fetch ONE page per Transfer()
// call. Many WIA 2.0 drivers (Brother, HP, Canon, ...) feed the whole stack as soon as the first
// transfer starts, so the second Transfer() fails with WIA_ERROR_BUSY while the remaining sheets
// run through unscanned. WIA 2.0's IWiaTransfer::Download delivers every page of the batch in a
// single call, one stream per page, which is how Windows Scan and NAPS2 handle feeders.
//
// The COM declarations below are adapted from NAPS2.Wia by Ben Olden-Cooligan (MIT licence,
// https://github.com/cyanfish/naps2-wia). See THIRD-PARTY-NOTICES.txt.

namespace Scan2Sides.Scanning.Wia2
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct PROPSPEC
    {
        public uint ulKind;          // 1 = PRSPEC_PROPID
        public IntPtr unionmember;   // the property ID

        public static PROPSPEC[] Of(int propId)
        {
            return new[] { new PROPSPEC { ulKind = 1, unionmember = new IntPtr(propId) } };
        }
    }

    /// <summary>PROPVARIANT, large enough for both 32- and 64-bit processes. Always used one at a time.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 24)]
    internal struct PROPVARIANT
    {
        [FieldOffset(0)] public ushort vt;
        [FieldOffset(8)] public int intVal;
        [FieldOffset(8)] public IntPtr ptr;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct WiaTransferParams
    {
        public int lMessage;
        public int lPercentComplete;
        public ulong ulTransferredBytes;
        public int hrErrorStatus;
    }

    [ComImport, Guid("98B5E8A0-29CC-491a-AAC0-E6DB4FDCCEB6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IWiaPropertyStorage
    {
        void ReadMultiple(uint cpspec,
            [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] PROPSPEC[] rgpspec,
            [Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] PROPVARIANT[] rgpropvar);
        void WriteMultiple(uint cpspec,
            [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] PROPSPEC[] rgpspec,
            [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] PROPVARIANT[] rgpropvar,
            uint propidNameFirst);
        void DeleteMultiple(uint cpspec, IntPtr rgpspec);
        void ReadPropertyNames(uint cpropid, IntPtr rgpropid, IntPtr rglpwstrName);
        void WritePropertyNames(uint cpropid, IntPtr rgpropid, IntPtr rglpwstrName);
        void DeletePropertyNames(uint cpropid, IntPtr rgpropid);
        void Commit(uint grfCommitFlags);
        void Revert();
        IntPtr Enum();
        void SetTimes(IntPtr pctime, IntPtr patime, IntPtr pmtime);
        void SetClass(IntPtr clsid);
        void Stat(IntPtr pstatpsstg);
        void GetPropertyAttributes(uint cpspec,
            [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] PROPSPEC[] rgpspec,
            [Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] uint[] rgflags,
            [Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] PROPVARIANT[] rgpropvar);
    }

    [ComImport, Guid("5e38b83c-8cf1-11d1-bf92-0060081ed811"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IEnumWIA_DEV_INFO
    {
        [PreserveSig]
        int Next(uint celt, [Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] IWiaPropertyStorage[] rgelt, out uint pceltFetched);
    }

    [ComImport, Guid("59970AF4-CD0D-44d9-AB24-52295630E582"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IEnumWiaItem2
    {
        [PreserveSig]
        int Next(uint cElt, [Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] IWiaItem2[] ppIWiaItem2, out uint pcEltFetched);
    }

    [ComImport, Guid("6CBA0075-1287-407d-9B77-CF0E030435CC"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IWiaItem2
    {
        IWiaItem2 CreateChildItem(int lItemFlags, int lCreationFlags, [MarshalAs(UnmanagedType.BStr)] string bstrItemName);
        void DeleteItem(int lFlags);
        IEnumWiaItem2 EnumChildItems(IntPtr pCategoryGUID);
        IWiaItem2 FindItemByName(int lFlags, [MarshalAs(UnmanagedType.BStr)] string bstrFullItemName);
        void GetItemCategory(out Guid pItemCategoryGUID);
        int GetItemType();
    }

    [ComImport, Guid("27d4eaaf-28a6-4ca5-9aab-e678168b9527"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IWiaTransferCallback
    {
        [PreserveSig]
        int TransferCallback(int lFlags, [In] ref WiaTransferParams pWiaTransferParams);
        void GetNextStream(int lFlags, [MarshalAs(UnmanagedType.BStr)] string bstrItemName,
            [MarshalAs(UnmanagedType.BStr)] string bstrFullItemName, out IStream ppDestination);
    }

    [ComImport, Guid("c39d6942-2f4e-4d04-92fe-4ef4d3a1de5a"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IWiaTransfer
    {
        void Download(int lFlags, IWiaTransferCallback pIWiaTransferCallback);
        void Upload(int lFlags, IStream pSource, IWiaTransferCallback pIWiaTransferCallback);
        void Cancel();
    }

    [ComImport, Guid("79C07CF1-CBDD-41ee-8EC3-F00080CADA7A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IWiaDevMgr2
    {
        IEnumWIA_DEV_INFO EnumDeviceInfo(int lFlags);
        IWiaItem2 CreateDevice(int lFlags, [MarshalAs(UnmanagedType.BStr)] string bstrDeviceID);
        IntPtr SelectDeviceDlg(IntPtr hwndParent, int lDeviceType, int lFlags, IntPtr pbstrDeviceID);
        IntPtr SelectDeviceDlgID(IntPtr hwndParent, int lDeviceType, int lFlags);
        void RegisterEventCallbackInterface(int lFlags, IntPtr bstrDeviceID, IntPtr pEventGUID, IntPtr pIWiaEventCallback, IntPtr pEventObject);
        void RegisterEventCallbackProgram(int lFlags, IntPtr a, IntPtr b, IntPtr c, IntPtr d, IntPtr e, IntPtr f, IntPtr g);
        void RegisterEventCallbackCLSID(int lFlags, IntPtr a, IntPtr b, IntPtr c, IntPtr d, IntPtr e, IntPtr f);

        [PreserveSig]
        int GetImageDlg(int lFlags, [MarshalAs(UnmanagedType.BStr)] string bstrDeviceID, IntPtr hwndParent,
            [MarshalAs(UnmanagedType.BStr)] string bstrFolderName, [MarshalAs(UnmanagedType.BStr)] string bstrFilename,
            ref int plNumFiles,
            [In, Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 5, ArraySubType = UnmanagedType.BStr)] ref string[] ppbstrFilePaths,
            ref IWiaItem2 ppItem);
    }

    [ComImport, Guid("B6C292BC-7C88-41ee-8B54-8EC92617E599")]
    internal class WiaDevMgr2 { }

    internal static class Native
    {
        [DllImport("ole32.dll")] public static extern int PropVariantClear(ref PROPVARIANT pvar);
        [DllImport("propsys.dll")] public static extern uint PropVariantGetElementCount(ref PROPVARIANT propvar);
        [DllImport("propsys.dll")] public static extern int PropVariantGetInt32Elem(ref PROPVARIANT propvar, uint iElem, out int pnVal);
        [DllImport("shlwapi.dll")] public static extern IStream SHCreateMemStream(IntPtr pInit, uint cbInit);
    }

    public class PropertyRange
    {
        public bool IsRange, IsList;
        public int Min, Max, Step;
        public List<int> Values = new List<int>();
    }

    /// <summary>Read and write WIA properties on a device, item or device-info object.</summary>
    internal static class Props
    {
        const ushort VT_I4 = 3, VT_BSTR = 8, VT_LPWSTR = 31, VT_UI4 = 19, VT_INT = 22;
        const uint WIA_PROP_RANGE = 0x10, WIA_PROP_LIST = 0x20;

        public static IWiaPropertyStorage Of(object comObject) { return (IWiaPropertyStorage)comObject; }

        public static bool TryGetInt(object comObject, int id, out int value)
        {
            value = 0;
            var pv = new PROPVARIANT[1];
            try
            {
                Of(comObject).ReadMultiple(1, PROPSPEC.Of(id), pv);
                if (pv[0].vt == VT_I4 || pv[0].vt == VT_UI4 || pv[0].vt == VT_INT) { value = pv[0].intVal; return true; }
                return false;
            }
            catch (COMException) { return false; }
            finally { Native.PropVariantClear(ref pv[0]); }
        }

        public static string GetString(object comObject, int id)
        {
            var pv = new PROPVARIANT[1];
            try
            {
                Of(comObject).ReadMultiple(1, PROPSPEC.Of(id), pv);
                if (pv[0].ptr == IntPtr.Zero) return null;
                if (pv[0].vt == VT_BSTR) return Marshal.PtrToStringBSTR(pv[0].ptr);
                if (pv[0].vt == VT_LPWSTR) return Marshal.PtrToStringUni(pv[0].ptr);
                return null;
            }
            catch (COMException) { return null; }
            finally { Native.PropVariantClear(ref pv[0]); }
        }

        /// <summary>Sets an int property. Returns false (never throws) if the driver rejects it.</summary>
        public static bool TrySetInt(object comObject, int id, int value)
        {
            var pv = new PROPVARIANT[1];
            pv[0].vt = VT_I4; pv[0].intVal = value;
            try
            {
                Of(comObject).WriteMultiple(1, PROPSPEC.Of(id), pv, 4098 /* WIA_IPA_FIRST */);
                return true;
            }
            catch (COMException) { return false; }
            catch (ArgumentException) { return false; }
        }

        public static PropertyRange GetRange(object comObject, int id)
        {
            var flags = new uint[1];
            var pv = new PROPVARIANT[1];
            var r = new PropertyRange();
            try
            {
                Of(comObject).GetPropertyAttributes(1, PROPSPEC.Of(id), flags, pv);
                int v;
                if ((flags[0] & WIA_PROP_RANGE) != 0)
                {
                    r.IsRange = true;
                    if (Native.PropVariantGetInt32Elem(ref pv[0], 0, out v) == 0) r.Min = v;
                    if (Native.PropVariantGetInt32Elem(ref pv[0], 2, out v) == 0) r.Max = v;
                    if (Native.PropVariantGetInt32Elem(ref pv[0], 3, out v) == 0) r.Step = v;
                }
                else if ((flags[0] & WIA_PROP_LIST) != 0)
                {
                    r.IsList = true;
                    uint n = Native.PropVariantGetElementCount(ref pv[0]);
                    for (uint i = 2; i < n; i++) // elements 0 and 1 are count and nominal value
                        if (Native.PropVariantGetInt32Elem(ref pv[0], i, out v) == 0) r.Values.Add(v);
                }
            }
            catch (COMException) { }
            catch (EntryPointNotFoundException) { }
            catch (DllNotFoundException) { }
            finally { Native.PropVariantClear(ref pv[0]); }
            return r;
        }

        /// <summary>Sets the closest value the driver allows (NAPS2's SetPropertyClosest). Returns the value used, or -1.</summary>
        public static int SetClosest(object comObject, int id, int wanted)
        {
            var r = GetRange(comObject, id);
            int v = wanted;
            if (r.IsList && r.Values.Count > 0)
            {
                int best = r.Values[0];
                foreach (var x in r.Values) if (Math.Abs(x - wanted) < Math.Abs(best - wanted)) best = x;
                v = best;
            }
            else if (r.IsRange && r.Max > 0)
            {
                v = Math.Min(Math.Max(wanted, r.Min), r.Max);
                if (r.Step > 0) v -= (v - r.Min) % r.Step;
            }
            return TrySetInt(comObject, id, v) ? v : -1;
        }
    }

    /// <summary>Receives one IStream per scanned page during IWiaTransfer::Download.</summary>
    [ComVisible(true)]
    internal class PageCollector : IWiaTransferCallback
    {
        const int MSG_STATUS = 1, MSG_END_OF_STREAM = 2, MSG_END_OF_TRANSFER = 3, MSG_DEVICE_STATUS = 5;

        readonly Queue<IStream> _streams = new Queue<IStream>();
        readonly Action<byte[]> _onPage;
        readonly Func<bool> _cancelled;
        public Exception PageError;   // an exception thrown by our own page handler
        public int DeviceStatus;      // last error the driver reported through the callback
        public int Pages;

        public PageCollector(Action<byte[]> onPage, Func<bool> cancelled) { _onPage = onPage; _cancelled = cancelled; }

        public int TransferCallback(int lFlags, ref WiaTransferParams p)
        {
            try
            {
                if (p.lMessage == MSG_END_OF_STREAM && _streams.Count > 0)
                {
                    var stream = _streams.Dequeue();
                    try
                    {
                        byte[] data = ReadAll(stream);
                        if (data.Length > 0 && PageError == null) { Pages++; _onPage(data); }
                    }
                    finally { Marshal.ReleaseComObject(stream); }
                }
                else if ((p.lMessage == MSG_DEVICE_STATUS || p.lMessage == MSG_END_OF_TRANSFER) && p.hrErrorStatus < 0)
                {
                    DeviceStatus = p.hrErrorStatus;
                }
            }
            catch (Exception ex) { PageError = ex; return 1; }
            return _cancelled() || PageError != null ? 1 /* S_FALSE: cancel */ : 0;
        }

        public void GetNextStream(int lFlags, string bstrItemName, string bstrFullItemName, out IStream ppDestination)
        {
            var stream = Native.SHCreateMemStream(IntPtr.Zero, 0);
            _streams.Enqueue(stream);
            ppDestination = stream;
        }

        static byte[] ReadAll(IStream s)
        {
            System.Runtime.InteropServices.ComTypes.STATSTG stat;
            s.Stat(out stat, 1 /* STATFLAG_NONAME */);
            s.Seek(0, 0 /* STREAM_SEEK_SET */, IntPtr.Zero);
            long size = stat.cbSize;
            var ms = new MemoryStream(size > 0 && size < int.MaxValue ? (int)size : 1 << 20);
            var buf = new byte[1 << 20];
            IntPtr pRead = Marshal.AllocCoTaskMem(4);
            try
            {
                while (true)
                {
                    s.Read(buf, buf.Length, pRead);
                    int n = Marshal.ReadInt32(pRead);
                    if (n <= 0) break;
                    ms.Write(buf, 0, n);
                }
            }
            finally { Marshal.FreeCoTaskMem(pRead); }
            return ms.ToArray();
        }
    }

    public class DeviceEntry { public string Id, Name; }

    /// <summary>The WIA 2.0 operations Scan2Sides needs.</summary>
    internal static class Wia2Api
    {
        public const int DIP_DEV_ID = 2, DIP_DEV_TYPE = 5, DIP_DEV_NAME = 7;
        public const int DPS_DOCUMENT_HANDLING_CAPABILITIES = 3086;
        public const int IPA_ITEM_NAME = 4098, IPA_DATATYPE = 4103;
        public const int IPS_DOCUMENT_HANDLING_SELECT = 3088, IPS_PAGES = 3096;
        public const int IPS_XRES = 6147, IPS_YRES = 6148, IPS_XPOS = 6149, IPS_YPOS = 6150, IPS_XEXTENT = 6151, IPS_YEXTENT = 6152;
        public const int IPS_MAX_HORIZONTAL_SIZE = 6165, IPS_MAX_VERTICAL_SIZE = 6166;
        public const int FRONT_ONLY = 32;

        static readonly Guid CategoryFeeder = new Guid("FE131934-F84C-42AD-8DA4-6129CDDD7288");
        static readonly Guid CategoryFlatbed = new Guid("FB607B1F-43F3-488B-855B-FB703EC342A6");

        public static IWiaDevMgr2 Manager() { return (IWiaDevMgr2)new WiaDevMgr2(); }

        public static List<DeviceEntry> ListDevices()
        {
            var list = new List<DeviceEntry>();
            var mgr = Manager();
            try
            {
                var e = mgr.EnumDeviceInfo(0x10 /* WIA_DEVINFO_ENUM_LOCAL */);
                while (true)
                {
                    var one = new IWiaPropertyStorage[1];
                    uint fetched;
                    if (e.Next(1, one, out fetched) != 0 || fetched != 1) break;
                    int type;
                    // StiDeviceType lives in the high word; 1 = scanner. Skip cameras and video devices.
                    if (Props.TryGetInt(one[0], DIP_DEV_TYPE, out type) && (type >> 16) != 0 && (type >> 16) != 1) { Marshal.ReleaseComObject(one[0]); continue; }
                    string id = Props.GetString(one[0], DIP_DEV_ID);
                    string name = Props.GetString(one[0], DIP_DEV_NAME);
                    if (id != null) list.Add(new DeviceEntry { Id = id, Name = string.IsNullOrEmpty(name) || name == "No friendly name" ? "Scanner" : name });
                    Marshal.ReleaseComObject(one[0]);
                }
                Marshal.ReleaseComObject(e);
            }
            finally { Marshal.ReleaseComObject(mgr); }
            return list;
        }

        public static List<IWiaItem2> Children(IWiaItem2 item)
        {
            var result = new List<IWiaItem2>();
            var e = item.EnumChildItems(IntPtr.Zero);
            if (e == null) return result;
            while (true)
            {
                var one = new IWiaItem2[1];
                uint fetched;
                if (e.Next(1, one, out fetched) != 0 || fetched != 1) break;
                result.Add(one[0]);
            }
            Marshal.ReleaseComObject(e);
            return result;
        }

        /// <summary>Picks the "Feeder" or "Flatbed" child of the device's root item.</summary>
        public static IWiaItem2 FindSourceItem(IWiaItem2 root, bool feeder, out bool exactMatch)
        {
            var kids = Children(root);
            IWiaItem2 found = null;
            Guid want = feeder ? CategoryFeeder : CategoryFlatbed;
            string wantName = feeder ? "Feeder" : "Flatbed";
            foreach (var k in kids)
            {
                Guid cat = Guid.Empty;
                try { k.GetItemCategory(out cat); } catch (COMException) { }
                if (cat == want) { found = k; break; }
            }
            if (found == null)
                foreach (var k in kids)
                    if (string.Equals(Props.GetString(k, IPA_ITEM_NAME), wantName, StringComparison.OrdinalIgnoreCase)) { found = k; break; }
            exactMatch = found != null;
            if (found == null && kids.Count > 0) found = kids[0];
            foreach (var k in kids) if (!ReferenceEquals(k, found)) Marshal.ReleaseComObject(k);
            return found;
        }
    }
}
