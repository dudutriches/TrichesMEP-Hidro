using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Autodesk.Revit.DB;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    internal sealed partial class ColetorLayoutSanitario
    {
        private sealed class Fonte
        {
            internal Fonte Pai;
            internal Document Doc;
            internal Transform ParaHost;
            internal Phase Fase;
            internal string Chave;
            internal RevitLinkInstance Link;
            internal readonly RecintoEntreParedes Cortes = new RecintoEntreParedes();
        }

        private readonly Document _doc;
        private readonly List<Fonte> _fontes = new List<Fonte>();
        private readonly Dictionary<string, AmbienteImplantacao> _ambientes = new Dictionary<string, AmbienteImplantacao>();
        private readonly Dictionary<string, int> _idsVinculados = new Dictionary<string, int>();
        private readonly List<string> _motivos = new List<string>();
        private readonly HashSet<int> _opcoes = new HashSet<int>();
        private bool _haVinculoDescarregado;

        internal ColetorLayoutSanitario(Document doc)
        {
            _doc = doc;
            var fase = doc.ActiveView?.get_Parameter(BuiltInParameter.VIEW_PHASE)?.AsElementId();
            _fontes.Add(new Fonte { Doc = doc, ParaHost = Transform.Identity, Chave = "host",
                Fase = (fase == null ? null : doc.GetElement(fase) as Phase) ?? UltimaSeUnica(doc) });
            ColetarVinculos(_fontes[0]);
        }

        private void ColetarVinculos(Fonte pai)
        {
            using (var coletor = new FilteredElementCollector(pai.Doc))
            foreach (var link in coletor.OfClass(typeof(RevitLinkInstance)).Cast<RevitLinkInstance>())
            {
                var tipo = pai.Doc.GetElement(link.GetTypeId()) as RevitLinkType;
                if (pai.Pai != null && tipo?.AttachmentType == AttachmentType.Overlay) continue;
                var vinculo = link.GetLinkDocument();
                if (vinculo == null) { _haVinculoDescarregado = true; continue; }
                if (JaNoCaminho(pai, vinculo)) continue;
                var fonte = new Fonte { Pai = pai, Link = link, Doc = vinculo, Chave = ChaveVinculo(pai, link.UniqueId),
                    ParaHost = pai.ParaHost.Multiply(link.GetTotalTransform()), Fase = FaseNoVinculo(tipo, pai.Fase, vinculo, pai.Pai != null) };
                _fontes.Add(fonte);
                ColetarVinculos(fonte);
            }
        }

        private static bool JaNoCaminho(Fonte fonte, Document documento)
        {
            for (var f = fonte; f != null; f = f.Pai)
                if (Equals(f.Doc, documento)) return true;
            return false;
        }

        private static Phase FaseNoVinculo(RevitLinkType tipo, Phase fase, Document vinculo, bool aninhado)
        {
            if (fase == null) return UltimaSeUnica(vinculo);
            ElementId faseLink = null;
            if (tipo != null)
                try { tipo.GetPhaseMap()?.TryGetValue(fase.Id, out faseLink); }
                catch (Autodesk.Revit.Exceptions.InvalidOperationException) { /* Vínculo sem mapa de fases. */ }
            if (faseLink != null) return vinculo.GetElement(faseLink) as Phase ?? UltimaSeUnica(vinculo);
            return ResolverSemMapa(tipo, fase, vinculo, aninhado);
        }

        private static Phase ResolverSemMapa(RevitLinkType tipo, Phase fase, Document vinculo, bool aninhado)
        {
            // O Revit também expõe anexos no host. Nesse caso a fase de referência é a do federado.
            string faseFederado = !aninhado && tipo?.IsNestedLink == true ? FaseDoFederado(tipo, fase)?.Name : null;
            return FaseSemMapa(vinculo.Phases.Cast<Phase>().ToArray(), fase.Name, f => f.Name, aninhado, faseFederado);
        }

        private static Phase FaseDoFederado(RevitLinkType tipo, Phase faseHost)
        {
            var idPai = tipo.GetParentId();
            if (!(tipo.Document.GetElement(idPai) is RevitLinkType pai)) return null;
            using (var coletor = new FilteredElementCollector(tipo.Document))
            {
                var documento = coletor.OfClass(typeof(RevitLinkInstance)).Cast<RevitLinkInstance>()
                    .Where(i => i.GetTypeId() == idPai).Select(i => i.GetLinkDocument()).FirstOrDefault(d => d != null);
                return documento == null ? null : FaseNoVinculo(pai, faseHost, documento, false);
            }
        }

        private static TFase FaseSemMapa<TFase>(TFase[] fases, string nomePai, Func<TFase, string> nome,
            bool aninhado, string faseFederado) where TFase : class
        {
            string referencia = aninhado ? nomePai : faseFederado;
            if (referencia == null) return fases.Length == 1 ? fases[0] : null;
            return fases.FirstOrDefault(f => nome(f) == referencia) ?? fases.LastOrDefault();
        }

        private static Phase UltimaSeUnica(Document doc) => doc.Phases.Size == 1 ? doc.Phases.get_Item(0) : null;

        internal ContextoImplantacao Ler(IReadOnlyList<PecaSanitaria> pecas, IReadOnlyList<FamilyInstance> chuveiros)
        {
            var selecionados = pecas.Select(p => (Peca: _doc.GetElement(new ElementId(p.Id)) as FamilyInstance, Tipo: p.Tipo, Fixa: false))
                .Concat(chuveiros.Select(f => (Peca: f, Tipo: TipoPecaSanitaria.Chuveiro, Fixa: true))).ToList();
            foreach (var v in selecionados)
                if (v.Peca?.DesignOption != null) _opcoes.Add(v.Peca.DesignOption.Id.IntegerValue);
            if (_opcoes.Count > 1 || selecionados.Select(v => NivelDaPeca(v.Peca)?.Id).Where(id => id != null).Distinct().Count() > 1)
                throw new ArgumentException("Selecione peças e referências de chuveiro no mesmo pavimento e na mesma opção de projeto.");
            if (_fontes[0].Fase != null && selecionados.Any(v => !Ativo(v.Peca, _fontes[0])))
                throw new ArgumentException("Há peças ou referências de chuveiro fora da fase da vista ativa.");
            var geometrias = new List<GeometriaPecaImplantacao>();
            foreach (var v in selecionados)
            {
                if (v.Peca == null) continue;
                var g = LerCorpo(_fontes[0], v.Peca, v.Tipo, v.Fixa);
                if (g == null) { _motivos.Add("Peça " + v.Peca.Id + " sem geometria utilizável para implantação."); continue; }
                g.Selecionada = true;
                var ambiente = EncontrarAmbiente(v.Peca, _fontes[0], g.CentroMm);
                g.AmbienteId = ambiente?.Id;
                if (ambiente == null) _motivos.Add("Peça " + v.Peca.Id + " sem perímetro fechado de ambiente ou box identificado na fase da vista.");
                geometrias.Add(g);
            }
            var ids = new HashSet<int>(selecionados.Select(v => v.Peca.Id.IntegerValue));
            var usados = new HashSet<string>(geometrias.Where(g => g.AmbienteId != null).Select(g => g.AmbienteId));
            if (_haVinculoDescarregado && geometrias.Any(g => g.AmbienteId == null))
                _motivos.Add("Há vínculos descarregados. Para comparar posições neste recinto, carregue o vínculo que contém suas paredes ou delimite o ambiente no projeto.");
            var ambientes = _ambientes.Values.Where(a => a != null && usados.Contains(a.Id)).ToList();
            foreach (var recinto in ambientes)
                LerVizinhos(recinto, geometrias, ids);
            LerParedesDasCaixas(geometrias);
            return new ContextoImplantacao { Ambientes = ambientes, Geometrias = geometrias,
                Motivo = string.Join(" ", _motivos.Distinct()) };
        }

        private GeometriaPecaImplantacao LerCorpo(Fonte fonte, FamilyInstance f, TipoPecaSanitaria tipo, bool fixa)
        {
            var g = CorpoImplantacao.Ler(f, fonte.ParaHost, Identidade(fonte.Chave, f.Id), tipo, fixa);
            if (g == null) return null;
            var face = f.HostFace;
            if (face != null && fonte.Doc.GetElement(face.ElementId) is RevitLinkInstance link &&
                face.LinkedElementId != ElementId.InvalidElementId && Parede(link.GetLinkDocument()?.GetElement(face.LinkedElementId)))
                g.ParedeHospedeiraId = Identidade(ChaveVinculo(fonte, link.UniqueId), face.LinkedElementId);
            else if (Parede(f.Host))
                g.ParedeHospedeiraId = Identidade(fonte.Chave, f.Host.Id);
            return g;
        }

        private static string ChaveVinculo(Fonte fonte, string id) =>
            fonte.Pai == null ? id : fonte.Chave + "/" + id;

        internal static Level NivelDaPeca(FamilyInstance p)
        {
            if (p.Document.GetElement(p.LevelId) is Level nivel) return nivel;
            foreach (var nome in new[] { BuiltInParameter.FAMILY_LEVEL_PARAM, BuiltInParameter.INSTANCE_REFERENCE_LEVEL_PARAM })
            {
                var dado = p.get_Parameter(nome);
                if (dado?.StorageType == StorageType.ElementId && p.Document.GetElement(dado.AsElementId()) is Level referencia)
                    return referencia;
            }
            // Famílias instaladas na face do piso podem ter LevelId e nível de referência vazios.
            if (p.Host is Level plano) return plano;
            if (p.Host is Floor piso && p.Document.GetElement(piso.LevelId) is Level pavimento) return pavimento;
            return null;
        }

        private int Identidade(string chave, ElementId id)
        {
            if (chave == "host") return id.IntegerValue;
            // O mesmo ElementId pode existir no host e em várias instâncias do mesmo vínculo.
            string k = chave + ":" + id.IntegerValue;
            if (!_idsVinculados.TryGetValue(k, out int local)) _idsVinculados[k] = local = -2 - _idsVinculados.Count;
            return local;
        }

        private bool Ativo(Element e, Fonte fonte)
        {
            if (e.DesignOption != null && (fonte.Link != null || !_opcoes.Contains(e.DesignOption.Id.IntegerValue))) return false;
            if (fonte.Fase == null) return false;
            if (!e.HasPhases()) return true;
            var estado = e.GetPhaseStatus(fonte.Fase.Id);
            return estado == ElementOnPhaseStatus.New || estado == ElementOnPhaseStatus.Existing;
        }

        private IEnumerable<Fonte> FontesAtivas() => _fontes.Where(FonteAtiva);

        private static bool MesmaPosicao(Transform a, Transform b) => a.AlmostEqual(b);

        // O mesmo arquivo na mesma posição, vinculado direto e dentro de outro vínculo, é uma arquitetura só: vale a preferida ou,
        // sem ela, o caminho mais curto.
        private static List<Fonte> SemRepetidas(IEnumerable<Fonte> fontes, Func<Transform, Transform, bool> mesmaPosicao, Fonte preferida)
        {
            var ordem = fontes.OrderBy(Nivel).ToList();
            return ordem.Where((f, i) => f == preferida || !ordem.Where((o, j) => j < i || o == preferida)
                .Any(o => Equals(o.Doc, f.Doc) && mesmaPosicao(o.ParaHost, f.ParaHost))).ToList();
        }

        // Os vínculos podem levar a mesma arquitetura a fases diferentes. A outra fase só é lida quando nenhuma das leituras deu
        // recinto na anterior: assim ela não muda o recinto que já havia nem concorre com ele.
        private static List<AmbienteImplantacao> RecintosPorFase(IEnumerable<Fonte> fontes, Func<Transform, Transform, bool> mesmaPosicao,
            Func<Phase, Phase, bool> mesmaFase, params Func<List<Fonte>, List<AmbienteImplantacao>>[] leituras)
        {
            var restantes = fontes.ToList();
            while (restantes.Count > 0)
            {
                var vez = SemRepetidas(restantes, mesmaPosicao, null);
                foreach (var ler in leituras)
                {
                    var recintos = ler(vez);
                    if (recintos.Count > 0) return recintos;
                }
                restantes = restantes.Except(vez).Where(f => !vez.Any(o => Equals(o.Doc, f.Doc) &&
                    mesmaPosicao(o.ParaHost, f.ParaHost) && mesmaFase(o.Fase, f.Fase))).ToList();
            }
            return new List<AmbienteImplantacao>();
        }

        private static int Nivel(Fonte fonte) => fonte.Pai == null ? 0 : 1 + Nivel(fonte.Pai);

        private bool FonteAtiva(Fonte fonte)
        {
            if (fonte.Fase == null) return false;
            return fonte.Pai == null || FonteAtiva(fonte.Pai) && AtivoNoPai(fonte);
        }

        private bool AtivoNoPai(Fonte fonte)
        {
            if (fonte.Pai.Pai == null) return Ativo(fonte.Link, fonte.Pai);
            // As opções selecionadas no host não identificam opções dentro de outro documento.
            return fonte.Link.DesignOption?.IsPrimary != false && LeituraDeVinculos.NaFase(fonte.Link, fonte.Pai.Fase.Id);
        }

        private AmbienteImplantacao EncontrarAmbiente(FamilyInstance f, Fonte origem, Ponto centro)
        {
            var baseHost = centro.EmPes();
            var sondas = new List<XYZ>();
            if (f.HasSpatialElementCalculationPoint)
                sondas.Add(origem.ParaHost.OfPoint(f.GetSpatialElementCalculationPoint()));
            var nivel = NivelDaPeca(f);
            XYZ pisoHost = null, sondaHost = null;
            if (nivel != null)
            {
                var local = origem.ParaHost.Inverse.OfPoint(baseHost);
                pisoHost = origem.ParaHost.OfPoint(new XYZ(local.X, local.Y, nivel.ProjectElevation));
                sondaHost = pisoHost + XYZ.BasisZ * (900 / Medida.MmPorPe);
                sondas.Add(sondaHost);
            }
            sondas.Add(baseHost + XYZ.BasisZ * (150 / Medida.MmPorPe));
            sondas.Add(baseHost);
            List<AmbienteImplantacao> entreParedes = null;
            var opcoes = RecintosPorFase(FontesAtivas(), MesmaPosicao, (a, b) => a.Id == b.Id,
                fontes => RecintosModelados(fontes, sondas),
                fontes => entreParedes = RecintosEntreParedes(fontes, sondaHost, pisoHost));
            if (opcoes.Count > 0 && opcoes != entreParedes)
            {
                var candidatos = opcoes.Where(a => !opcoes.Any(b => b.BoxConfirmado) || a.BoxConfirmado).ToList();
                var comParedes = candidatos.Where(a => a.Paredes.Count > 0).ToList();
                if (comParedes.Count > 0) candidatos = comParedes;
                var host = candidatos.Where(a => a.Id.StartsWith("host:", StringComparison.Ordinal)).ToList();
                if (host.Count == 1) return host[0];
                if (candidatos.Count == 1) return candidatos[0];
                _motivos.Add("Há perímetros de ambiente concorrentes nas fontes. Confirme o recinto antes de deslocar as peças.");
                return null;
            }
            if (opcoes.Count != 1) return null;
            var fechado = opcoes[0];
            if (!_ambientes.TryGetValue(fechado.Id, out var obtido))
                _ambientes[fechado.Id] = obtido = fechado;
            _motivos.Add(fechado.Id.Contains(":corte:")
                ? "Perímetro inferido pelas paredes e pelos vãos com porta e verga. Confira os acabamentos e a abertura das portas."
                : "Perímetro reconstruído a partir de quatro faces físicas fechadas no plano de corte do mesmo pavimento.");
            return obtido;
        }

        private List<AmbienteImplantacao> RecintosModelados(List<Fonte> fontes, List<XYZ> sondas)
        {
            var opcoes = new List<AmbienteImplantacao>();
            foreach (var fonte in fontes)
            {
                var inversa = fonte.ParaHost.Inverse;
                foreach (var amostra in sondas)
                {
                    XYZ p = inversa.OfPoint(amostra);
                    var candidatos = new SpatialElement[] { fonte.Doc.GetRoomAtPoint(p, fonte.Fase), fonte.Doc.GetSpaceAtPoint(p, fonte.Fase) };
                    foreach (var sala in candidatos.Where(s => s != null && Ativo(s, fonte)))
                    {
                        string id = fonte.Chave + ":" + sala.UniqueId;
                        if (!_ambientes.TryGetValue(id, out var ambiente)) _ambientes[id] = ambiente = LerSala(sala, fonte, id);
                        if (ambiente != null && !opcoes.Contains(ambiente)) opcoes.Add(ambiente);
                    }
                    if (candidatos.Any(c => c != null)) break;
                }
                // Uma base do box explicitamente modelada tem precedência sobre o perímetro do banheiro inteiro.
                var solidos = RecintosSolidos(fonte, sondas, opcoes.Count == 0 || !opcoes.Any(a => a.BoxConfirmado));
                foreach (var recinto in solidos)
                    if (!opcoes.Contains(recinto)) opcoes.Add(recinto);
            }
            return opcoes;
        }

        private List<AmbienteImplantacao> RecintosEntreParedes(List<Fonte> fontes, XYZ sondaHost, XYZ pisoHost)
        {
            var opcoes = new List<AmbienteImplantacao>();
            if (sondaHost == null) return opcoes;
            foreach (var fonte in fontes)
            {
                var recinto = fonte.Cortes.Ler(fonte.Doc, fonte.ParaHost, sondaHost.EmMm(), pisoHost.EmMm(), fonte.Chave,
                    e => Ativo(e, fonte), eid => Identidade(fonte.Chave, eid));
                if (recinto != null) opcoes.Add(recinto);
            }
            return opcoes;
        }

        private IEnumerable<AmbienteImplantacao> RecintosSolidos(Fonte fonte, List<XYZ> sondas, bool procurar)
        {
            if (!procurar) yield break;
            var inversa = fonte.ParaHost.Inverse;
            var locais = sondas.Select(inversa.OfPoint).ToList();
            // Uma base de box está no piso; o ponto de cálculo de um aparelho de parede pode estar acima dela.
            var a = new XYZ(locais.Min(p=>p.X)-0.02, locais.Min(p=>p.Y)-0.02, locais.Min(p=>p.Z)-3.2);
            var b = new XYZ(locais.Max(p=>p.X)+0.02, locais.Max(p=>p.Y)+0.02, locais.Max(p=>p.Z)+0.02);
            using (var caixa = new Outline(a,b))
            using (var filtro = new BoundingBoxIntersectsFilter(caixa))
            using (var categorias = new ElementMulticategoryFilter(new[] { BuiltInCategory.OST_GenericModel,
                BuiltInCategory.OST_Floors, BuiltInCategory.OST_PlumbingFixtures, BuiltInCategory.OST_MEPSpaces }))
            using (var coletor = new FilteredElementCollector(fonte.Doc))
            foreach (var e in coletor.WhereElementIsNotElementType().WherePasses(filtro).WherePasses(categorias))
            {
                if (!Ativo(e, fonte) || e is SpatialElement) continue;
                string nome = e is FamilyInstance f ? ColetorPecasSanitarias.Nome(f) : e.Name;
                bool box = Regex.IsMatch(ColetorPecasSanitarias.TextoComparavel(nome),
                    @"\b(piso (do |de )?box|base (do |de )?(box|duche)|shower (tray|pan))\b");
                if (!box && !EspacoIfc(e)) continue;
                string id = fonte.Chave + ":" + e.UniqueId;
                if (!_ambientes.TryGetValue(id, out var ambiente))
                    _ambientes[id] = ambiente = LerFechamento(e, fonte, id, box);
                // Uma caixa alinhada aos eixos de um IfcSpace não prova que um ponto está no seu contorno.
                if (ambiente == null) continue;
                double piso = ambiente.ContornosMm[0][0].Z;
                if (sondas.Any(p => p.Z * Medida.MmPorPe >= piso - 50 && p.Z * Medida.MmPorPe <= piso + 3000 &&
                    ContemXY(ambiente.ContornosMm, p.EmMm()))) yield return ambiente;
            }
        }

        private static bool EspacoIfc(Element e)
        {
            foreach (var item in new[] { e, e.Document.GetElement(e.GetTypeId()) }.Where(v => v != null))
            {
                if (Regex.IsMatch(item.Name ?? "", @"\bIfcSpace(Type)?\b", RegexOptions.IgnoreCase)) return true;
                foreach (Parameter p in item.Parameters)
                {
                    if (p.StorageType != StorageType.String || !p.HasValue) continue;
                    string nome = ColetorPecasSanitarias.TextoComparavel(p.Definition.Name).Replace(" ","");
                    if (nome != "ifcentity" && nome != "ifcclass" && nome != "exporttoifcas" &&
                        nome != "ifcexportas" && p.Id.IntegerValue != (int)BuiltInParameter.IFC_EXPORT_ELEMENT_AS &&
                        p.Id.IntegerValue != (int)BuiltInParameter.IFC_EXPORT_ELEMENT_TYPE_AS) continue;
                    if (Regex.IsMatch(p.AsString() ?? "", @"^\s*IfcSpace(Type)?\s*$", RegexOptions.IgnoreCase)) return true;
                }
            }
            return false;
        }

        private AmbienteImplantacao LerFechamento(Element e, Fonte fonte, string id, bool baseBox)
        {
            using (var op = new Options { DetailLevel = ViewDetailLevel.Medium })
            {
                var candidatos = CorpoImplantacao.Solidos(e.get_Geometry(op), fonte.ParaHost)
                    .SelectMany(s => s.Item1.Faces.Cast<Face>().OfType<PlanarFace>()
                    .Where(f => (baseBox ? 1 : -1) * s.Item2.OfVector(f.FaceNormal).Z >= 0.998)
                    .Select(f => new { Face = f, Transform = s.Item2 })).OrderByDescending(v => v.Face.Area).ToList();
                // Não extrapolar uma subface isolada ou múltiplos volumes de piso para obter um recinto.
                if (candidatos.Count != 1) return null;
                var face = candidatos[0];
                var contornos = face.Face.GetEdgesAsCurveLoops().Select(l => (IReadOnlyList<Ponto>)l
                    .SelectMany(c => { var pts = c.Tessellate(); return pts.Take(pts.Count-1); })
                    .Select(p => face.Transform.OfPoint(p).EmMm()).ToArray()).ToList();
                if (contornos.Count == 0 || contornos.Any(l => l.Count < 3)) return null;
                var paredes = ParedesNasBordas(contornos, fonte, op);
                return new AmbienteImplantacao(id, contornos, paredes) { BoxConfirmado = baseBox || NomeDeBox(e.Name) };
            }
        }

        internal static bool ContemXY(IReadOnlyList<IReadOnlyList<Ponto>> loops, Ponto p)
        {
            bool dentro = false;
            foreach (var loop in loops)
            for (int i = 0, j = loop.Count-1; i < loop.Count; j = i++)
            {
                var a = loop[i]; var b = loop[j];
                if ((a.Y > p.Y) != (b.Y > p.Y) && p.X < (b.X-a.X)*(p.Y-a.Y)/(b.Y-a.Y)+a.X) dentro = !dentro;
            }
            return dentro;
        }

        private List<ParedeImplantacao> ParedesNasBordas(List<IReadOnlyList<Ponto>> contornos, Fonte fonte, Options op)
        {
            var paredes = new List<ParedeImplantacao>();
            var locais = contornos.SelectMany(c => c).Select(p => fonte.ParaHost.Inverse.OfPoint(p.EmPes())).ToList();
            var min = new XYZ(locais.Min(p=>p.X)-1, locais.Min(p=>p.Y)-1, locais.Min(p=>p.Z));
            var max = new XYZ(locais.Max(p=>p.X)+1, locais.Max(p=>p.Y)+1, locais.Max(p=>p.Z)+4);
            using (var envelope = new Outline(min,max))
            using (var filtro = new BoundingBoxIntersectsFilter(envelope))
            using (var coletor = new FilteredElementCollector(fonte.Doc))
            foreach (var parede in coletor.OfCategory(BuiltInCategory.OST_Walls).WhereElementIsNotElementType().WherePasses(filtro))
            {
                if (!Ativo(parede, fonte)) continue;
                foreach (var s in CorpoImplantacao.Solidos(parede.get_Geometry(op), fonte.ParaHost))
                foreach (var face in s.Item1.Faces.Cast<Face>().OfType<PlanarFace>())
                {
                    if (Math.Abs(s.Item2.OfVector(face.FaceNormal).Z) > 0.01) continue;
                    var inversa = s.Item2.Inverse;
                    foreach (var loop in contornos)
                    for (int i = 0; i < loop.Count; i++)
                    {
                        var a = loop[i]; var b = loop[(i+1)%loop.Count];
                        var inicio = a.EmPes() + 2*XYZ.BasisZ; var fim = b.EmPes() + 2*XYZ.BasisZ;
                        // Exigir coincidência com face física, dentro de seu recorte, inclusive nos lados do trecho.
                        if (new[] {0.02,0.25,0.5,0.75,0.98}.All(t => {
                            var proj = face.Project(inversa.OfPoint(inicio + t*(fim-inicio)));
                            return proj != null && proj.Distance <= 15 / Medida.MmPorPe && face.IsInside(proj.UVPoint);
                        })) paredes.Add(new ParedeImplantacao(Identidade(fonte.Chave, parede.Id), a, b));
                    }
                }
            }
            return paredes;
        }

        private AmbienteImplantacao LerSala(SpatialElement sala, Fonte fonte, string id)
        {
            var contornos = new List<IReadOnlyList<Ponto>>();
            var paredes = new List<ParedeImplantacao>();
            using (var op = new SpatialElementBoundaryOptions { SpatialElementBoundaryLocation = SpatialElementBoundaryLocation.Finish })
            {
                var loops = sala.GetBoundarySegments(op);
                if (loops == null || loops.Count == 0) return null;
                foreach (var loop in loops)
                {
                    var pontos = new List<Ponto>();
                    foreach (var segmento in loop)
                    {
                        Element dono = fonte.Doc.GetElement(segmento.ElementId);
                        int? parede = null;
                        if (Parede(dono)) parede = Identidade(fonte.Chave, dono.Id);
                        else if (dono is RevitLinkInstance link && segmento.LinkElementId != ElementId.InvalidElementId &&
                            Parede(link.GetLinkDocument()?.GetElement(segmento.LinkElementId)))
                            parede = Identidade(ChaveVinculo(fonte, link.UniqueId), segmento.LinkElementId);
                        using (var curva = segmento.GetCurve())
                        {
                            var amostras = curva.Tessellate().Select(p => fonte.ParaHost.OfPoint(p).EmMm()).ToList();
                            for (int i = 0; i + 1 < amostras.Count; i++)
                            {
                                pontos.Add(amostras[i]);
                                if (parede.HasValue && curva is Line)
                                    paredes.Add(new ParedeImplantacao(parede.Value, amostras[i], amostras[i+1]));
                            }
                        }
                    }
                    if (pontos.Count < 3) return null;
                    contornos.Add(pontos);
                }
            }
            string nome = sala.get_Parameter(BuiltInParameter.ROOM_NAME)?.AsString() ?? sala.Name;
            return new AmbienteImplantacao(id, contornos, paredes) { BoxConfirmado = NomeDeBox(nome) };
        }

        internal static bool NomeDeBox(string nome) => Regex.IsMatch(ColetorPecasSanitarias.TextoComparavel(nome).Trim(),
            @"^(box( (de banho|de chuveiro|do chuveiro|fem(inino)?|masc(ulino)?))?|cabine de (banho|duche)|shower (stall|enclosure))( \d+)?$");

        private static bool Parede(Element e) => e?.Category?.Id.IntegerValue == (int)BuiltInCategory.OST_Walls;

        private void LerVizinhos(AmbienteImplantacao ambiente, List<GeometriaPecaImplantacao> geometrias, HashSet<int> ids)
        {
            var pontos = ambiente.ContornosMm.SelectMany(loop => loop).ToList();
            // As peças vizinhas são as da fase em que o recinto foi lido.
            var dona = _fontes.First(f => ambiente.Id.StartsWith(f.Chave + ":", StringComparison.Ordinal));
            foreach (var fonte in SemRepetidas(FontesAtivas(), MesmaPosicao, dona))
            {
                var inv = fonte.ParaHost.Inverse;
                var locais = pontos.SelectMany(p => new[] { inv.OfPoint(p.EmPes() - XYZ.BasisZ),
                    inv.OfPoint(p.EmPes() + 10 * XYZ.BasisZ) }).ToList();
                var min = new XYZ(locais.Min(p => p.X), locais.Min(p => p.Y), locais.Min(p => p.Z));
                var max = new XYZ(locais.Max(p => p.X), locais.Max(p => p.Y), locais.Max(p => p.Z));
                using (var caixa = new Outline(min, max))
                using (var espacial = new BoundingBoxIntersectsFilter(caixa))
                using (var categorias = new ElementMulticategoryFilter(new[] { BuiltInCategory.OST_PlumbingFixtures,
                    BuiltInCategory.OST_PipeAccessory, BuiltInCategory.OST_MechanicalEquipment, BuiltInCategory.OST_GenericModel }))
                using (var coletor = new FilteredElementCollector(fonte.Doc))
                foreach (var f in coletor.OfClass(typeof(FamilyInstance)).WherePasses(espacial).WherePasses(categorias).Cast<FamilyInstance>())
                {
                    int id = Identidade(fonte.Chave, f.Id);
                    if (ids.Contains(id) || !Ativo(f, fonte)) continue;
                    var tipo = ColetorPecasSanitarias.UsoNaInstancia(f);
                    if (tipo == TipoPecaSanitaria.Desconhecido && f.Category.Id.IntegerValue != (int)BuiltInCategory.OST_PlumbingFixtures) continue;
                    var g = LerCorpo(fonte, f, tipo, true);
                    if (g == null || EncontrarAmbiente(f, fonte, g.CentroMm) != ambiente) continue;
                    g.AmbienteId = ambiente.Id;
                    geometrias.Add(g); ids.Add(id);
                }
            }
        }
    }
}
