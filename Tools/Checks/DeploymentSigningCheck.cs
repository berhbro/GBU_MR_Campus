using System;
using System.IO;
using System.Linq;
using System.Reflection;

// Read-only check against the compiled editor implementation and two real APKs.
public static class DeploymentSigningCheck
{
    public static int Main(string[] args)
    {
        if (args.Length != 5)
        {
            Console.Error.WriteLine("Usage: DeploymentSigningCheck <editor assembly> <Unity Editor/Data> <project Library/ScriptAssemblies> <new APK> <installed APK copy>");
            return 2;
        }
        string android = Path.Combine(args[1], "PlaybackEngines", "AndroidPlayer");
        AppDomain.CurrentDomain.AssemblyResolve += (sender, e) =>
        {
            string name = new AssemblyName(e.Name).Name + ".dll";
            foreach (string directory in new[] { args[2], Path.Combine(args[1], "Managed"), Path.Combine(args[1], "Managed", "UnityEngine"), android })
            {
                string path = Path.Combine(directory, name);
                if (File.Exists(path)) return Assembly.LoadFrom(path);
            }
            return null;
        };
        try
        {
            Type guard = Assembly.LoadFrom(args[0]).GetType("CampusSafeDeployment", true);
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Static;
            MethodInfo read = guard.GetMethod("ReadSigners", flags);
            MethodInfo compare = guard.GetMethod("RequireSameSigners", flags);
            string java = Path.Combine(android, "OpenJDK", "bin", "java.exe");
            string signer = Path.Combine(android, "SDK", "build-tools", "34.0.0", "lib", "apksigner.jar");
            var incoming = (string[])read.Invoke(null, new object[] { java, signer, args[3] });
            var installed = (string[])read.Invoke(null, new object[] { java, signer, args[4] });
            if (incoming.Length == 0 || installed.Length == 0) throw new Exception("No certificate parsed");
            compare.Invoke(null, new object[] { incoming, installed });
            compare.Invoke(null, new object[] { incoming.Select(value => value.ToUpperInvariant()).ToArray(), installed });
            Console.WriteLine("PASS: real incoming/installed APK signatures match, including case-insensitive comparison.");
            foreach (var candidate in new[] { new[] { new string('0', 64) }, new string[0] })
            {
                bool rejected = false;
                try { compare.Invoke(null, new object[] { candidate, installed }); }
                catch (TargetInvocationException e)
                {
                    if (e.InnerException.GetType().FullName != "UnityEditor.Build.BuildFailedException") throw;
                    rejected = true;
                }
                if (!rejected) throw new Exception("Unsafe signature accepted");
            }
            Console.WriteLine("PASS: different and missing certificates rejected.");
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }
}
