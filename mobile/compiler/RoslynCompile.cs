using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

public static class Program
{
    private static string _roslynDir;

    public static int Main(string[] args)
    {
        if (args.Length < 4)
        {
            Console.Error.WriteLine("Usage: RoslynCompile <gameDataDir> <assemblyName> <outputDll> <src1.cs> [src2.cs ...]");
            return 1;
        }
        _roslynDir = args[0];
        AssemblyLoadContext.Default.Resolving += ResolveFromGameDir;
        return RunCompile(args[0], args[1], args[2], args);
    }

    private static Assembly ResolveFromGameDir(AssemblyLoadContext ctx, AssemblyName name)
    {
        string path = Path.Combine(_roslynDir, name.Name + ".dll");
        if (File.Exists(path))
        {
            return ctx.LoadFromAssemblyPath(path);
        }
        return null;
    }

    private static bool HasClrHeader(string path)
    {
        try
        {
            using (FileStream fs = File.OpenRead(path))
            using (BinaryReader br = new BinaryReader(fs))
            {
                if (fs.Length < 0x100) return false;
                if (br.ReadUInt16() != 0x5A4D) return false;
                fs.Position = 0x3C;
                int peOff = br.ReadInt32();
                if (peOff <= 0 || peOff + 0x100 > fs.Length) return false;
                fs.Position = peOff;
                if (br.ReadUInt32() != 0x00004550) return false;
                fs.Position = peOff + 24;
                ushort magic = br.ReadUInt16();
                int ddOff = peOff + 24 + (magic == 0x20B ? 112 : 96);
                fs.Position = ddOff + 14 * 8;
                uint clrRva = br.ReadUInt32();
                uint clrSize = br.ReadUInt32();
                return clrRva != 0 && clrSize >= 72;
            }
        }
        catch
        {
            return false;
        }
    }

    private static int RunCompile(string gameDataDir, string asmName, string outPath, string[] args)
    {
        List<SyntaxTree> trees = new List<SyntaxTree>();
        CSharpParseOptions parseOpts = CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Latest);
        for (int i = 3; i < args.Length; i++)
        {
            string srcPath = args[i];
            string text = File.ReadAllText(srcPath);
            trees.Add(CSharpSyntaxTree.ParseText(text, parseOpts, srcPath));
        }

        List<MetadataReference> refs = new List<MetadataReference>();
        foreach (string dll in Directory.GetFiles(gameDataDir, "*.dll"))
        {
            string fn = Path.GetFileName(dll);
            if (fn.StartsWith("Microsoft.CodeAnalysis", StringComparison.OrdinalIgnoreCase)) continue;
            if (!HasClrHeader(dll)) continue;
            refs.Add(MetadataReference.CreateFromFile(dll));
        }

        CSharpCompilationOptions opts = new CSharpCompilationOptions(
            OutputKind.DynamicallyLinkedLibrary,
            optimizationLevel: OptimizationLevel.Release,
            allowUnsafe: false,
            nullableContextOptions: NullableContextOptions.Disable);

        CSharpCompilation comp = CSharpCompilation.Create(asmName, trees, refs, opts);

        string outDir = Path.GetDirectoryName(Path.GetFullPath(outPath));
        if (!string.IsNullOrEmpty(outDir)) Directory.CreateDirectory(outDir);

        var result = comp.Emit(outPath);
        foreach (var diag in result.Diagnostics)
        {
            if (diag.Severity == DiagnosticSeverity.Error || diag.Severity == DiagnosticSeverity.Warning)
            {
                Console.WriteLine(diag.ToString());
            }
        }
        if (!result.Success)
        {
            Console.Error.WriteLine("Compilation failed.");
            return 2;
        }
        Console.WriteLine("Compiled OK: " + outPath);
        return 0;
    }
}
