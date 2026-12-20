using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;

// C# 5 para o Add-Type do Windows PowerShell 5.1. Ler somente metadados evita
// executar inicializadores do add-in ou exigir uma sessao aberta do Revit.
public static class ContratoPublico
{
    private const BindingFlags Declarados = BindingFlags.Public | BindingFlags.NonPublic |
        BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    public static string[] Ler(string dll, string pastaRevit)
    {
        var pastas = new[] { Path.GetDirectoryName(dll), pastaRevit };
        ResolveEventHandler resolver = (sender, args) =>
        {
            Assembly carregada = AppDomain.CurrentDomain.ReflectionOnlyGetAssemblies()
                .FirstOrDefault(a => a.FullName == args.Name);
            if (carregada != null) return carregada;
            string arquivo = new AssemblyName(args.Name).Name + ".dll";
            foreach (string pasta in pastas.Where(p => !String.IsNullOrEmpty(p)))
            {
                string caminho = Path.Combine(pasta, arquivo);
                if (File.Exists(caminho)) return Assembly.ReflectionOnlyLoadFrom(caminho);
            }
            return Assembly.ReflectionOnlyLoad(args.Name);
        };
        AppDomain.CurrentDomain.ReflectionOnlyAssemblyResolve += resolver;
        try
        {
            Assembly assembly = Assembly.ReflectionOnlyLoadFrom(dll);
            var linhas = new SortedSet<string>(StringComparer.Ordinal);
            linhas.Add("assembly " + assembly.GetName().Name);
            foreach (Type tipo in assembly.GetExportedTypes())
                linhas.UnionWith(Assinaturas(tipo));
            return linhas.ToArray();
        }
        finally
        {
            AppDomain.CurrentDomain.ReflectionOnlyAssemblyResolve -= resolver;
        }
    }

    private static IEnumerable<string> Assinaturas(Type tipo)
    {
        string prefixo = tipo + " ";
        yield return prefixo + "type " + (tipo.IsAbstract ? "abstract " : "") + (tipo.IsSealed ? "sealed " : "") +
            (tipo.IsInterface ? "interface" : "extends " + tipo.BaseType) + Restricoes(tipo.GetGenericArguments());
        // Uma obrigacao abstrata nova tambem quebra implementacoes ja compiladas.
        if (tipo.IsAbstract && !tipo.IsSealed)
            yield return prefixo + "abstract slots " + tipo.GetMethods(Declarados).Count(m => m.IsAbstract);
        foreach (Type contrato in tipo.GetInterfaces().Where(i => i.IsVisible))
            yield return prefixo + "implements " + contrato;

        foreach (FieldInfo campo in tipo.GetFields(Declarados))
        {
            if (!campo.IsPublic && !campo.IsFamily && !campo.IsFamilyOrAssembly) continue;
            yield return prefixo + "field " + Visibilidade(campo.IsPublic, campo.IsFamily) +
                (campo.IsStatic ? "static " : "") + (campo.IsInitOnly ? "readonly " : "") + campo.FieldType + " " + campo.Name +
                (campo.IsLiteral ? " = " + Valor(campo.GetRawConstantValue()) : "");
        }

        // Cada acessor tem seu proprio contrato. Adicionar um setter preserva o getter.
        var metodos = tipo.GetMethods(Declarados).Cast<MethodBase>().Concat(tipo.GetConstructors(Declarados));
        foreach (MethodBase metodo in metodos)
        {
            if (!metodo.IsPublic && !metodo.IsFamily && !metodo.IsFamilyOrAssembly) continue;
            string flags = (metodo.IsAbstract ? "abstract " : "") + Visibilidade(metodo.IsPublic, metodo.IsFamily) +
                (metodo.IsStatic ? "static " : "") + (metodo.IsFinal ? "final " : "") +
                (metodo.IsVirtual ? ((metodo.Attributes & MethodAttributes.NewSlot) != 0 ? "virtual " : "override ") : "") +
                (metodo.IsSpecialName && !metodo.IsConstructor ? "special " : "");
            var genericos = metodo.IsGenericMethod ? metodo.GetGenericArguments() : Type.EmptyTypes;
            string nome = metodo.Name;
            if (genericos.Length > 0) nome += "<" + String.Join(",", genericos.Select(g => g.Name)) + ">";
            string retorno = metodo.IsConstructor ? "" : ((MethodInfo)metodo).ReturnType + " ";
            yield return prefixo + "method " + flags + retorno + nome +
                "(" + String.Join(", ", metodo.GetParameters().Select(Parametro)) + ")" + Restricoes(genericos);
        }
    }

    private static string Visibilidade(bool publico, bool protegido)
    {
        return publico ? "public " : protegido ? "protected " : "protected internal ";
    }

    private static string Restricoes(Type[] genericos)
    {
        return String.Concat(genericos.Select(g => " where " + g.Name + " " + g.GenericParameterAttributes +
            String.Concat(g.GetGenericParameterConstraints().Select(t => " " + t).OrderBy(s => s, StringComparer.Ordinal))));
    }

    private static string Parametro(ParameterInfo parametro)
    {
        bool lista = parametro.GetCustomAttributesData().Any(a => a.AttributeType.FullName == "System.ParamArrayAttribute");
        return (lista ? "params " : "") + (parametro.IsOut ? "out " : parametro.IsIn ? "in " : "") +
            parametro.ParameterType + " " + parametro.Name +
            (parametro.IsOptional ? " = " + Valor(parametro.RawDefaultValue) : "");
    }

    private static string Valor(object valor)
    {
        if (valor == null) return "null";
        if (valor is string || valor is char)
            return "\"" + valor.ToString().Replace("\\", "\\\\").Replace("\"", "\\\"")
                .Replace("\r", "\\r").Replace("\n", "\\n") + "\"";
        if (valor is double || valor is float)
            return ((IFormattable)valor).ToString("R", CultureInfo.InvariantCulture);
        return Convert.ToString(valor, CultureInfo.InvariantCulture);
    }
}
