using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using LibMpv.Interop;

namespace LibMpvSharp.Tests;

public sealed class MpvNativeLibraryTests
{
    [Fact]
    public void SetPath_RequiresAFileName()
    {
        Assert.Throws<ArgumentNullException>(() => MpvNativeLibrary.SetPath(null!));
        Assert.Throws<ArgumentException>(() => MpvNativeLibrary.SetPath(""));
        Assert.Throws<ArgumentException>(() => MpvNativeLibrary.SetPath("  "));
    }

    [Fact]
    public void SetPath_AfterFirstNativeCallThrows()
    {
        NativeMethods.mpv_client_api_version();
        Assert.Throws<InvalidOperationException>(() => MpvNativeLibrary.SetPath("another-library"));
    }

    [Fact]
    public void ExplicitPath_IsResolvedLazilyAndCanBeCorrectedAfterLoadFailure()
    {
        // A fresh interop assembly has its own resolver and handle, independent of other tests.
        var context = new AssemblyLoadContext("libmpv explicit path", isCollectible: true);
        try
        {
            Assembly interop = context.LoadFromAssemblyPath(typeof(NativeMethods).Assembly.Location);
            var setPath = interop.GetType(typeof(MpvNativeLibrary).FullName!)!
                .GetMethod(nameof(MpvNativeLibrary.SetPath))!.CreateDelegate<Action<string>>();
            var getVersion = interop.GetType(typeof(NativeMethods).FullName!)!
                .GetMethod(nameof(NativeMethods.mpv_client_api_version))!.CreateDelegate<Func<CULong>>();

            string missing = Path.Combine(AppContext.BaseDirectory, Guid.NewGuid().ToString("N"));
            setPath(missing);
            Assert.Contains(missing, Assert.Throws<DllNotFoundException>(() => getVersion()).Message);

            if (OperatingSystem.IsWindows())
            {
                const string name = "libmpv-2.dll";
                string deployed = Path.Combine(AppContext.BaseDirectory, "runtimes", RuntimeInformation.RuntimeIdentifier, "native", name);
                setPath(File.Exists(deployed) ? deployed : Path.Combine(AppContext.BaseDirectory, name));
                Assert.NotEqual(0u, (uint)getVersion().Value);
                Assert.Throws<InvalidOperationException>(() => setPath(missing));
            }
        }
        finally
        {
            context.Unload();
        }
    }
}
