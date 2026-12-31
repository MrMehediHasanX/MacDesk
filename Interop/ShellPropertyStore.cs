using System;
using System.Runtime.InteropServices;

namespace MacDesk.Interop
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct PropertyKey
    {
        internal Guid FormatId;
        internal uint PropertyId;
    }

    [StructLayout(LayoutKind.Explicit, Size = 24)]
    internal struct PropVariant
    {
        [FieldOffset(0)]
        internal ushort Type;

        [FieldOffset(8)]
        internal IntPtr StringValue;
    }

    [ComImport]
    [Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IPropertyStore
    {
        [PreserveSig]
        int GetCount(out uint count);

        [PreserveSig]
        int GetAt(uint index, out PropertyKey key);

        [PreserveSig]
        int GetValue(ref PropertyKey key, out PropVariant value);

        [PreserveSig]
        int SetValue(ref PropertyKey key, ref PropVariant value);

        [PreserveSig]
        int Commit();
    }

    internal static class ShellPropertyStore
    {
        private static readonly Guid PropertyStoreInterfaceId =
            new Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99");

        private static readonly PropertyKey AppUserModelIdKey = new PropertyKey
        {
            FormatId = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"),
            PropertyId = 5
        };

        internal static string GetAppUserModelIdForWindow(IntPtr window)
        {
            IPropertyStore propertyStore;
            var interfaceId = PropertyStoreInterfaceId;
            var result = SHGetPropertyStoreForWindow(window, ref interfaceId, out propertyStore);
            return result < 0 ? null : ReadAppUserModelId(propertyStore);
        }

        internal static string GetAppUserModelIdForFile(string path)
        {
            IPropertyStore propertyStore;
            var interfaceId = PropertyStoreInterfaceId;
            var result = SHGetPropertyStoreFromParsingName(
                path,
                IntPtr.Zero,
                0,
                ref interfaceId,
                out propertyStore);
            return result < 0 ? null : ReadAppUserModelId(propertyStore);
        }

        private static string ReadAppUserModelId(IPropertyStore propertyStore)
        {
            if (propertyStore == null)
            {
                return null;
            }

            try
            {
                var key = AppUserModelIdKey;
                PropVariant value;
                var result = propertyStore.GetValue(ref key, out value);
                if (result < 0)
                {
                    return null;
                }

                try
                {
                    return (value.Type == 8 || value.Type == 31) && value.StringValue != IntPtr.Zero
                        ? Marshal.PtrToStringUni(value.StringValue)
                        : null;
                }
                finally
                {
                    PropVariantClear(ref value);
                }
            }
            finally
            {
                Marshal.ReleaseComObject(propertyStore);
            }
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        private static extern int SHGetPropertyStoreFromParsingName(
            string path,
            IntPtr bindContext,
            uint flags,
            ref Guid interfaceId,
            out IPropertyStore propertyStore);

        [DllImport("shell32.dll", PreserveSig = true)]
        private static extern int SHGetPropertyStoreForWindow(
            IntPtr window,
            ref Guid interfaceId,
            out IPropertyStore propertyStore);

        [DllImport("ole32.dll", PreserveSig = true)]
        private static extern int PropVariantClear(ref PropVariant value);
    }
}
