using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.Shafts
{
    /// <summary>As louças, os aparelhos, as bancadas e os vidros de box de uma leitura. O nome diz o que é peça antes da geometria: a
    /// que ele não reconhece não é medida.</summary>
    internal sealed class LeitorDePecas
    {
        private readonly List<PecaLida> _lidas = new List<PecaLida>();
        // Num prédio de 71 mil elementos, os pares de nomes diferentes são uns 400, e cada um passa por dezenas de padrões.
        private readonly Dictionary<(Document, ElementId, bool), (string Nome, string Tipo)> _nomes =
            new Dictionary<(Document, ElementId, bool), (string, string)>();
        private readonly Dictionary<(PapelDaFonte, TipoLido?, string, string, string), TipoDePeca> _respostas =
            new Dictionary<(PapelDaFonte, TipoLido?, string, string, string), TipoDePeca>();

        internal IReadOnlyList<PecaLida> Lidas => _lidas;

        /// <summary>Não lê a geometria.</summary>
        internal TipoDePeca Reconhecer(Element elemento, PapelDaFonte papel, TipoLido? daCategoria, string classe)
        {
            if (papel == PapelDaFonte.Est) return TipoDePeca.Nenhuma; // nem o nome é lido
            var (nome, tipo) = Nomes(elemento);
            return Peca(papel, daCategoria, classe, nome, tipo);
        }

        /// <summary>Falso na peça sem nenhuma parte, ou sem área em planta.</summary>
        /// <param name="vinculo">Nulo no projeto aberto.</param>
        internal bool Ler(Element elemento, TipoDePeca tipo, IReadOnlyList<Bloco> partes, string vinculo, Transform paraHost)
        {
            Ponto? frente = tipo == TipoDePeca.Armario ? FrenteDoArmario(elemento, paraHost) : null;
            PecaLida peca = Medir(tipo, partes, RegrasDaLeitura.Referencia(tipo, elemento.Id.ToString(), vinculo), frente);
            if (peca == null) return false;
            _lidas.Add(peca);
            return true;
        }

        private static Ponto? FrenteDoArmario(Element elemento, Transform paraHost)
        {
            // Uma caixa importada não diz de que lado ficam as portas.
            if (!(elemento is FamilyInstance instancia) || (BuiltInCategory)elemento.Category.Id.IntegerValue is not
                (BuiltInCategory.OST_Casework or BuiltInCategory.OST_Furniture or BuiltInCategory.OST_FurnitureSystems)) return null;
            try
            {
                XYZ frente = instancia.FacingOrientation;
                if (frente == null) return null;
                XYZ v = paraHost.OfVector(frente);
                return new Ponto(v.X, v.Y, v.Z);
            }
            catch (System.Exception ex) when (VigasDaPrevia.FalhaGeometrica(ex)) { return null; }
        }

        // Os do tipo são lidos uma vez por tipo. O do elemento só vale para ele quando vem do IFC; sem ele, é o da família.
        private (string Nome, string Tipo) Nomes(Element elemento)
        {
            string doElemento = ElementoDoModelo.NomeIfc(elemento);
            var chave = (elemento.Document, elemento.GetTypeId(), doElemento == null);
            if (!_nomes.TryGetValue(chave, out var nomes)) _nomes[chave] = nomes = ElementoDoModelo.Nomes(elemento);
            return (doElemento ?? nomes.Nome, nomes.Tipo);
        }

        private TipoDePeca Peca(PapelDaFonte papel, TipoLido? daCategoria, string classe, string nome, string tipo)
        {
            var chave = (papel, daCategoria, classe, nome, tipo);
            if (!_respostas.TryGetValue(chave, out TipoDePeca peca))
                _respostas[chave] = peca = RegrasDaLeitura.Peca(papel, daCategoria, classe, nome, tipo);
            return peca;
        }

        private static PecaLida Medir(TipoDePeca tipo, IReadOnlyList<Bloco> partes, string referencia, Ponto? frente)
        {
            if (partes.Count == 0) return null;
            RegiaoEmPlanta corpo = ContornosEmPlanta.MenorRetangulo(partes.Select(parte => parte.Regiao.Contorno));
            if (corpo == null) return null;
            // O retângulo de um móvel em L inclui a quina vazia. Sem uma parte que cubra a base, só avisa da interferência.
            if (frente.HasValue && !partes.Any(p => PrismaDoElemento.CobreABorda(p.Regiao, corpo))) frente = null;
            var volumes = tipo is TipoDePeca.Bancada or TipoDePeca.Box
                ? partes.Select(p => (p.Regiao, p.FundoMm, p.TopoMm)).ToArray() : null;
            return new PecaLida(tipo, corpo, partes.Min(parte => parte.FundoMm), partes.Max(parte => parte.TopoMm), referencia, frente,
                volumes);
        }
    }
}
