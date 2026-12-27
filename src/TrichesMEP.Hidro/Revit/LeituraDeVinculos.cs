using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;

namespace TrichesMEP.Hidro.Revit
{
    /// <summary>O modelo aberto ou uma instância de vínculo, com a posição e a fase dela na vista.</summary>
    internal sealed class FonteDoModelo
    {
        internal FonteDoModelo(FonteDoModelo pai, ElementId instancia, string id, string nome, Document documento, ElementId fase,
            Transform paraHost, bool emOpcaoSecundaria)
        {
            Pai = pai;
            Instancia = instancia;
            Id = id;
            Nome = nome;
            Documento = documento;
            Fase = fase == null || fase == ElementId.InvalidElementId ? null : fase;
            ParaHost = paraHost;
            EmOpcaoSecundaria = emOpcaoSecundaria;
        }

        /// <summary>Nulo no modelo aberto.</summary>
        internal FonteDoModelo Pai { get; }
        /// <summary>A instância do vínculo, no documento de <see cref="Pai"/>. Nula no modelo aberto.</summary>
        internal ElementId Instancia { get; }
        /// <summary>O mesmo em toda leitura do documento: "modelo" e o UniqueId de cada instância do caminho.</summary>
        internal string Id { get; }
        /// <summary>O caminho como os textos o mostram: "modelo / nome do vínculo [id]".</summary>
        internal string Nome { get; }
        internal Document Documento { get; }
        /// <summary>A fase da vista, levada à fonte. Nula quando não foi identificada.</summary>
        internal ElementId Fase { get; }
        internal Transform ParaHost { get; }
        /// <summary>A instância, ou uma acima dela, está em opção secundária dentro de um vínculo.</summary>
        internal bool EmOpcaoSecundaria { get; }
        /// <summary>Falso no vínculo descarregado, que sai sem documento, fase nem posição.</summary>
        internal bool Carregada => Documento != null;
        /// <summary>Vínculo com mais de uma fase, e nenhuma corresponde à da vista.</summary>
        internal bool FaseIncerta => Pai != null && Carregada && Fase == null && Documento.Phases.Size > 1;
    }

    /// <summary>O modelo aberto e os vínculos dele, aninhados ou não, na fase da vista.</summary>
    internal static class LeituraDeVinculos
    {
        /// <summary>
        /// Cada fonte sai antes dos vínculos dela, e o percurso anda junto com quem lê: se um vínculo falha, o que já foi lido
        /// continua valendo. <paramref name="opcaoAtivaNoModelo"/> decide só no modelo aberto; dentro de um vínculo, a opção
        /// secundária marca a fonte.
        /// </summary>
        internal static IEnumerable<FonteDoModelo> Fontes(Document doc, View vista, Func<Element, bool> opcaoAtivaNoModelo) =>
            Percorrer(new FonteDoModelo(null, null, "modelo", "modelo", doc,
                vista.get_Parameter(BuiltInParameter.VIEW_PHASE)?.AsElementId(), Transform.Identity, false), opcaoAtivaNoModelo);

        /// <summary>Existente ou novo na fase. Com a fase nula ou inválida, todo elemento conta.</summary>
        internal static bool NaFase(Element elemento, ElementId fase)
        {
            if (fase == null || fase == ElementId.InvalidElementId || !elemento.HasPhases()) return true;
            var estado = elemento.GetPhaseStatus(fase);
            return estado == ElementOnPhaseStatus.Existing || estado == ElementOnPhaseStatus.New;
        }

        private static IEnumerable<FonteDoModelo> Percorrer(FonteDoModelo fonte, Func<Element, bool> opcaoAtivaNoModelo)
        {
            yield return fonte;
            if (!fonte.Carregada) yield break;
            using (var busca = new FilteredElementCollector(fonte.Documento))
                foreach (var vinculo in busca.OfClass(typeof(RevitLinkInstance)).Cast<RevitLinkInstance>())
                {
                    var tipo = fonte.Documento.GetElement(vinculo.GetTypeId()) as RevitLinkType;
                    // Dentro de um vínculo, a sobreposição não vem junto.
                    if (fonte.Pai == null ? !opcaoAtivaNoModelo(vinculo) : tipo?.AttachmentType == AttachmentType.Overlay) continue;
                    bool secundaria = fonte.Pai != null && vinculo.DesignOption?.IsPrimary == false || fonte.EmOpcaoSecundaria;
                    if (!NaFase(vinculo, fonte.Fase)) continue;
                    var documento = vinculo.GetLinkDocument();
                    string id = fonte.Id + "/" + vinculo.UniqueId, nome = $"{fonte.Nome} / {vinculo.Name} [{vinculo.Id}]";
                    if (documento != null && JaNoCaminho(fonte, documento)) continue;
                    var vinculada = documento == null
                        ? new FonteDoModelo(fonte, vinculo.Id, id, nome, null, null, null, secundaria)
                        : new FonteDoModelo(fonte, vinculo.Id, id, nome, documento, FaseNoVinculo(tipo, fonte.Fase, documento),
                            fonte.ParaHost.Multiply(vinculo.GetTotalTransform()), secundaria);
                    foreach (var f in Percorrer(vinculada, opcaoAtivaNoModelo)) yield return f;
                }
        }

        private static bool JaNoCaminho(FonteDoModelo fonte, Document documento)
        {
            for (var f = fonte; f != null; f = f.Pai)
                if (f.Documento.Equals(documento)) return true;
            return false;
        }

        private static ElementId FaseNoVinculo(RevitLinkType tipo, ElementId fase, Document documento)
        {
            ElementId correspondente = null;
            if (tipo != null && fase != null)
                try { tipo.GetPhaseMap().TryGetValue(fase, out correspondente); }
                catch (Autodesk.Revit.Exceptions.InvalidOperationException) { /* Vínculo sem mapa de fases. */ }
            return correspondente ?? (documento.Phases.Size == 1 ? documento.Phases.get_Item(0).Id : null);
        }
    }
}
