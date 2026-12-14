using System;
using System.IO;
using System.Reflection;
using System.Runtime.Serialization;

// Standalone check for the real compiled OnTrigger method. No Unity native calls,
// PlayerPrefs access, device connection, or scene construction are used.
public static class AnchorTriggerGuardCheck
{
    public static int Main(string[] args)
    {
        if (args.Length != 3)
        {
            Console.Error.WriteLine("Usage: AnchorTriggerGuardCheck <compiled Assembly-CSharp.dll> <Library/ScriptAssemblies> <Unity managed UnityEngine directory>");
            return 2;
        }
        AppDomain.CurrentDomain.AssemblyResolve += (sender, e) =>
        {
            string name = new AssemblyName(e.Name).Name + ".dll";
            foreach (string directory in new[] { args[1], args[2] })
            {
                string path = Path.Combine(directory, name);
                if (File.Exists(path)) return Assembly.LoadFrom(path);
            }
            return null;
        };
        try
        {
            Type hostType = Assembly.LoadFrom(args[0]).GetType("TwoPointCalibration", true);
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            FieldInfo phase = hostType.GetField("phase", flags);
            FieldInfo generation = hostType.GetField("anchorGeneration", flags);
            MethodInfo trigger = hostType.GetMethod("OnTrigger", flags);
            foreach (string state in new[] { "RestoringAnchor", "RestoreFailed" })
            {
                // Bypass MonoBehaviour construction: only pure field access and the
                // early trigger guard are exercised outside the Unity process.
                object host = FormatterServices.GetUninitializedObject(hostType);
                phase.SetValue(host, Enum.Parse(phase.FieldType, state));
                generation.SetValue(host, 17);
                for (int i = 0; i < 20; i++) trigger.Invoke(host, null);
                if (phase.GetValue(host).ToString() != state || (int)generation.GetValue(host) != 17)
                    throw new Exception("Trigger changed the recovery state in " + state);
                Console.WriteLine("PASS: " + state + " ignores repeated trigger clicks without entering calibration.");
            }
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e);
            return 1;
        }
    }
}
