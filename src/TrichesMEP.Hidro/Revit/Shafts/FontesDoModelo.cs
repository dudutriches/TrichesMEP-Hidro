using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Autodesk.Revit.DB;
using TrichesMEP.Hidro.Core.Shafts;

namespace TrichesMEP.Hidro.Revit.Shafts
{
    /// <summary>O projeto aberto e os vínculos dele, com o nome curto que a janela e os textos mostram e o papel sugerido.
    /// </summary>
    internal static class FontesDoModelo
    {
        private const string NomeDoModelo = "Projeto aberto";

        // O vínculo IFC pode trazer as duas: "Estrutura.ifc.RVT". O ponto do próprio nome, como em "Torre 1.2", fica.
        private static readonly Regex Extensoes =
            new Regex(@"(\.(rvt|ifc|ifcxml|ifczip))+$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>O projeto aberto sai primeiro. Vem também o vínculo em opção secundária dentro de outro, que a leitura só
        /// conta em aviso.</summary>
        internal static IReadOnlyList<FonteDoModelo> Ler(Document doc, View vista) =>
            LeituraDeVinculos.Fontes(doc, vista, vinculo => !ElementoDoModelo.EmOpcaoSecundaria(vinculo)).ToList();

        /// <summary>O nome do arquivo sem a extensão. Dois vínculos com o mesmo nome levam o id da instância; no aninhado, os ids
        /// do caminho até ele.</summary>
        internal static IReadOnlyList<string> Nomes(IReadOnlyList<FonteDoModelo> fontes)
        {
            List<string> nomes = fontes.Select(Nome).ToList();
            ILookup<string, string> iguais = nomes.ToLookup(nome => nome);
            return fontes.Select((fonte, i) =>
                fonte.Pai == null || iguais[nomes[i]].Count() == 1 ? nomes[i] : $"{nomes[i]} [{IdsDoCaminho(fonte)}]").ToList();
        }

        /// <summary>Pela quantidade de elementos de cada categoria, sem ler geometria nem parâmetro.</summary>
        internal static IReadOnlyList<PapelDaFonte> Sugerir(IReadOnlyList<FonteDoModelo> fontes) =>
            RegrasDaLeitura.Papeis(fontes.Select(Contagem).ToList());

        private static string Nome(FonteDoModelo fonte)
        {
            if (fonte.Pai == null) return NomeDoModelo;
            Element instancia = fonte.Pai.Documento.GetElement(fonte.Instancia);
            return Extensoes.Replace((ElementoDoModelo.TipoDoRevit(instancia) ?? instancia).Name, "");
        }

        private static string IdsDoCaminho(FonteDoModelo fonte) =>
            fonte.Pai.Pai == null ? fonte.Instancia.ToString() : $"{IdsDoCaminho(fonte.Pai)}/{fonte.Instancia}";

        // Nula no vínculo descarregado, e vazia no de opção secundária, que não é lido.
        private static IReadOnlyDictionary<TipoLido, int> Contagem(FonteDoModelo fonte)
        {
            if (fonte.EmOpcaoSecundaria) return new Dictionary<TipoLido, int>();
            return !fonte.Carregada ? null : ElementoDoModelo.TipoPelaCategoria.GroupBy(par => par.Value, par => par.Key)
                .ToDictionary(tipo => tipo.Key, tipo => tipo.Sum(categoria => Quantos(fonte.Documento, categoria)));
        }

        private static int Quantos(Document documento, BuiltInCategory categoria)
        {
            using (var busca = new FilteredElementCollector(documento))
                return busca.OfCategory(categoria).WhereElementIsNotElementType().GetElementCount();
        }
    }
}
