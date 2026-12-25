using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace SpawnDev.MultiMedia.Windows
{
    /// <summary>
    /// COM objects through the interfaces the compiler generates (<see cref="GeneratedComInterfaceAttribute"/>): nothing of it needs .NET's built-in COM, which a trimmed app has switched off and Native AOT does not have.
    /// Every object is a wrapper of its own (<see cref="UniqueComInterfaceMarshaller{T}"/>), because only such a one can be let go at once: <see cref="ComObject.FinalRelease"/> does nothing on a shared wrapper, and a picture's
    /// samples and buffers must not wait for the garbage collector.
    /// </summary>
    internal static unsafe class Com
    {
        /// <summary>A wrapper for the object at <paramref name="pointer"/>, with a reference of its own: the caller's stays the caller's.</summary>
        public static T Wrap<T>(IntPtr pointer) where T : class => UniqueComInterfaceMarshaller<T>.ConvertToManaged((void*)pointer) ?? throw new InvalidOperationException($"No {typeof(T).Name} was returned.");

        /// <summary>As <see cref="Wrap"/>, for a pointer a function handed out: its reference is taken over.</summary>
        public static T Take<T>(IntPtr pointer) where T : class { try { return Wrap<T>(pointer); } finally { if (pointer != IntPtr.Zero) Marshal.Release(pointer); } }

        /// <summary>The object's own pointer to its interface <typeparamref name="T"/>, with a reference the caller has to release.</summary>
        public static IntPtr Pointer<T>(T value) where T : class => (IntPtr)UniqueComInterfaceMarshaller<T>.ConvertToUnmanaged(value);

        /// <summary>Lets the object go now. Null is fine.</summary>
        public static void Release(object? value)
        {
            if (value is ComObject generated) generated.FinalRelease();
            else if (value != null && Marshal.IsComObject(value)) Marshal.ReleaseComObject(value);      // what is not converted yet: WASAPI, DXGI, DirectShow
        }

        /// <summary>Makes an object of the class <paramref name="clsid"/>.</summary>
        public static T Create<T>(Guid clsid, uint context = H264MFT.CLSCTX_INPROC_SERVER) where T : class
        {
            var unknown = new Guid("00000000-0000-0000-C000-000000000046"); MF.ThrowOnFailure(H264MFT.CoCreateInstance(ref clsid, IntPtr.Zero, context, ref unknown, out var pointer)); return Take<T>(pointer);
        }
    }
}
