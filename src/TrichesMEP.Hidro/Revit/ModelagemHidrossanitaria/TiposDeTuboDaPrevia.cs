using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    internal sealed class PerfilTuboDaPrevia
    {
        internal int SistemaId { get; }
        internal int TipoId { get; }
        internal string Sistema { get; }
        internal string Tipo { get; }
        internal PerfilTuboDaPrevia(PipingSystemType sistema,PipeType tipo)
        { SistemaId=sistema.Id.IntegerValue; TipoId=tipo.Id.IntegerValue; Sistema=sistema.Name; Tipo=tipo.Name; }
        public override string ToString() => Sistema + " · " + Tipo;
    }
    // As preferências de roteamento pertencem ao PipeType. O par sistema/tipo vem de tubos
    // efetivamente usados no projeto, priorizando a ligação existente do aparelho e o DN.
    internal sealed class TiposDeTuboDaPrevia
    {
        private sealed class Amostra
        {
            internal int Id;
            internal PipeType Tipo;
            internal bool SerieSanitaria;
            internal bool MesmoNivel;
            internal ElementId Sistema;
            internal Curve Eixo;
            internal double Dn;
            internal TipoTrechoSanitario Rede;
        }
        private readonly List<Amostra> _amostras = new List<Amostra>();
        private readonly Dictionary<TipoTrechoSanitario,ElementId> _sistemasDestino = new Dictionary<TipoTrechoSanitario,ElementId>();
        private readonly Dictionary<int,HashSet<int>> _ligados = new Dictionary<int,HashSet<int>>();
        private readonly Dictionary<(int,double),bool> _diametros = new Dictionary<(int,double),bool>();
        private readonly Dictionary<(int?,TipoTrechoSanitario,double,bool),Amostra[]> _preferidas = new Dictionary<(int?,TipoTrechoSanitario,double,bool),Amostra[]>();
        private readonly ElementId _tipoPadrao;
        private readonly PipeType[] _tipos;
        private readonly PipingSystemType[] _sistemas;
        private readonly HashSet<int> _usadosEmOutrasRedes = new HashSet<int>();
        private readonly Dictionary<(TipoTrechoSanitario,double),PerfilTuboDaPrevia> _escolhas = new Dictionary<(TipoTrechoSanitario,double),PerfilTuboDaPrevia>();
        private readonly Func<TipoTrechoSanitario,double,IReadOnlyList<PerfilTuboDaPrevia>,PerfilTuboDaPrevia> _escolher;
        internal HashSet<string> Notas { get; } = new HashSet<string>();
        internal HashSet<string> Pendencias { get; } = new HashSet<string>();
        internal Level Nivel { get; }

        internal TiposDeTuboDaPrevia(Document doc, View vista, ImplantacaoSanitaria opcao,
            Func<TipoTrechoSanitario,double,IReadOnlyList<PerfilTuboDaPrevia>,PerfilTuboDaPrevia> escolher)
        {
            _escolher=escolher;
            _tipoPadrao=doc.GetDefaultElementTypeId(ElementTypeGroup.PipeType);
            _tipos=new FilteredElementCollector(doc).OfClass(typeof(PipeType)).Cast<PipeType>().ToArray();
            // Classificar cada sistema uma vez por prévia, inclusive os que não servem ao ramal.
            var sistemas = new FilteredElementCollector(doc).OfClass(typeof(PipingSystemType)).Cast<PipingSystemType>()
                .Select(s => (Tipo: s, Classe: s.SystemClassification, Rede: RedeDoSistema(s.SystemClassification, s.Name))).ToArray();
            _sistemas = sistemas.Where(s => s.Rede.HasValue).Select(s => s.Tipo).ToArray();
            var sistemasPorId = sistemas.ToDictionary(s => s.Tipo.Id.IntegerValue);
            foreach (var d in opcao.Rede.DestinosSelecionados)
            {
                var c = DestinosDeDescarga.Portas(doc.GetElement(new ElementId(d.ElementoId)))?.Lookup(d.ConectorId);
                var s = c == null ? null : DestinosDeDescarga.Sistema(c);
                if (s != null) _sistemasDestino[d.Rede] = s.Id;
            }
            var familias = opcao.Pecas.Select(p => doc.GetElement(new ElementId(p.Id)) as FamilyInstance).Where(f => f != null).ToArray();
            var niveis = familias.Select(f => doc.GetElement(f.LevelId) as Level).Where(l => l != null)
                .GroupBy(l => l.Id.IntegerValue).Select(g => g.First()).ToList();
            double z = opcao.Rede.Trechos.First().InicioMm.Z / Medida.MmPorPe;
            Nivel = niveis.Count == 1 ? niveis[0] : vista.GenLevel ?? new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>()
                .OrderBy(l => Math.Abs(l.ProjectElevation-z)).FirstOrDefault();
            foreach (var f in familias) _ligados[f.Id.IntegerValue] = TubosLigados(f);
            var fase = vista.get_Parameter(BuiltInParameter.VIEW_PHASE)?.AsElementId();
            var opcoes = familias.Where(f => f.DesignOption != null).Select(f => f.DesignOption.Id.IntegerValue).ToArray();
            var tiposPorId = _tipos.Where(t => !Incompativel(t.Name)).ToDictionary(t => t.Id.IntegerValue,
                t => (Tipo: t, Sanitario: UsoSanitario(t.Name.ToLowerInvariant())));
            foreach (var tubo in new FilteredElementCollector(doc).OfClass(typeof(Pipe)).Cast<Pipe>())
            {
                if (tubo.DesignOption != null && !opcoes.Contains(tubo.DesignOption.Id.IntegerValue)) continue;
                if (fase != null && fase != ElementId.InvalidElementId && tubo.HasPhases())
                {
                    var situacao = tubo.GetPhaseStatus(fase);
                    if (situacao != ElementOnPhaseStatus.New && situacao != ElementOnPhaseStatus.Existing) continue;
                }
                var id = tubo.get_Parameter(BuiltInParameter.RBS_PIPING_SYSTEM_TYPE_PARAM)?.AsElementId();
                if (id == null || !sistemasPorId.TryGetValue(id.IntegerValue, out var sistema)) continue;
                int tipoId = tubo.GetTypeId().IntegerValue;
                if (sistema.Classe != MEPSystemClassification.Sanitary && sistema.Classe != MEPSystemClassification.Vent)
                { _usadosEmOutrasRedes.Add(tipoId); continue; }
                if (!sistema.Rede.HasValue || !tiposPorId.TryGetValue(tipoId, out var tipo)) continue;
                var eixo = (tubo.Location as LocationCurve)?.Curve;
                if (eixo == null) continue;
                _amostras.Add(new Amostra { Id=tubo.Id.IntegerValue, Tipo=tipo.Tipo, SerieSanitaria=tipo.Sanitario,
                    MesmoNivel=tubo.ReferenceLevel?.Id == Nivel?.Id, Sistema=id, Eixo=eixo, Dn=tubo.Diameter*Medida.MmPorPe, Rede=sistema.Rede.Value });
            }
        }

        internal (ElementId Sistema,ElementId Tipo)? Escolher(TrechoSanitario trecho)
        {
            var centro = (trecho.InicioMm.EmPes()+trecho.FimMm.EmPes())/2;
            var amostra = AmostraMaisProxima(trecho, centro, serieDeEsgoto: false);
            if (amostra != null) return (amostra.Sistema,amostra.Tipo.Id);
            // A série sanitária usada no aparelho é evidência para o material da ventilação.
            // O sistema continua sendo obrigatoriamente Vent e precisa ser inequívoco.
            if (trecho.Tipo == TipoTrechoSanitario.Ventilacao)
            {
                var vent=_sistemas.Where(s=>s.SystemClassification==MEPSystemClassification.Vent).ToArray();
                if (vent.Length==1)
                {
                    var a = AmostraMaisProxima(trecho, centro, serieDeEsgoto: true);
                    if (a != null)
                    {
                        Notas.Add($"Ventilação DN {trecho.DnMm:0}: {vent[0].Name}, com a série sanitária {a.Tipo.Name} do arranjo.");
                        return (vent[0].Id,a.Tipo.Id);
                    }
                }
            }
            var chave=(trecho.Tipo,trecho.DnMm);
            if (!_escolhas.TryGetValue(chave,out var perfil))
                _escolhas[chave]=perfil=PerfilDeCatalogo(trecho);
            return perfil == null ? ((ElementId,ElementId)?)null : (new ElementId(perfil.SistemaId),new ElementId(perfil.TipoId));
        }

        private Amostra AmostraMaisProxima(TrechoSanitario trecho, XYZ centro, bool serieDeEsgoto)
        {
            var chave = (trecho.PecaId,trecho.Tipo,trecho.DnMm,serieDeEsgoto);
            if (!_preferidas.TryGetValue(chave,out var amostras))
            {
                _ligados.TryGetValue(trecho.PecaId ?? -1,out var ligados);
                bool Ligado(Amostra a) => ligados?.Contains(a.Id) == true;
                bool secundaria = trecho.Tipo == TipoTrechoSanitario.Gordura || trecho.Tipo == TipoTrechoSanitario.Servico;
                _sistemasDestino.TryGetValue(trecho.Tipo,out var fixo);
                var elegiveis = _amostras.Where(a => serieDeEsgoto
                    ? a.Rede == TipoTrechoSanitario.Esgoto && a.SerieSanitaria
                    : (fixo == null || a.Sistema == fixo) && (a.Rede == trecho.Tipo || secundaria && a.Rede == TipoTrechoSanitario.Esgoto && Ligado(a)))
                    .Where(a => Serve(a.Tipo,trecho.DnMm));
                // A proximidade só desempata tubos com a mesma evidência de ligação, DN e pavimento.
                var melhores = elegiveis.GroupBy(a => (Ligado(a), Math.Abs(a.Dn-trecho.DnMm) < 0.5, a.MesmoNivel))
                    .OrderByDescending(g => g.Key).FirstOrDefault();
                amostras = melhores?.ToArray() ?? Array.Empty<Amostra>();
                if (amostras.Length > 1 && amostras.All(a => a.Sistema == amostras[0].Sistema && a.Tipo.Id == amostras[0].Tipo.Id))
                    amostras = new[]{amostras[0]};
                _preferidas.Add(chave,amostras);
            }
            if (amostras.Length < 2) return amostras.FirstOrDefault();
            return amostras.OrderBy(a => a.Eixo.Distance(centro)).ThenBy(a => a.Id).First();
        }

        private bool Serve(PipeType tipo,double dnMm)
        {
            var chave=(tipo.Id.IntegerValue,dnMm);
            if (_diametros.TryGetValue(chave,out bool serve)) return serve;
            return _diametros[chave]=SegmentoAceita(tipo,dnMm,0.5);
        }

        internal static bool SegmentoAceita(PipeType tipo, double dnMm, double toleranciaMm)
        {
            using (var cond=new RoutingConditions(RoutingPreferenceErrorLevel.None))
            using (var diametro=new RoutingCondition(dnMm/Medida.MmPorPe))
            {
                cond.AppendCondition(diametro);
                var id=tipo.RoutingPreferenceManager.GetMEPPartId(RoutingPreferenceRuleGroupType.Segments,cond);
                var segmento=id == null ? null : tipo.Document.GetElement(id) as PipeSegment;
                return segmento?.GetSizes().Any(s => Math.Abs(s.NominalDiameter*Medida.MmPorPe-dnMm)<toleranciaMm) == true;
            }
        }

        private static bool UsoSanitario(string nome) => nome.Contains("esgot") || nome.Contains("sanit") || nome.Contains("waste") ||
            nome.Contains("sewer") || nome.Contains("dwv") || nome.Contains("vent") || nome.Contains("esg");
        internal static TipoTrechoSanitario? RedeDoSistema(MEPSystemClassification classe, string nome)
        {
            if (classe != MEPSystemClassification.Sanitary && classe != MEPSystemClassification.Vent) return null;
            // Uma série de tubos pode servir a esgoto e pluvial. O sistema escolhido para o ramal é específico.
            if (ColetorPecasSanitarias.NomeDeSistemaPluvial(nome) || Incompativel(nome)) return null;
            string n = ColetorPecasSanitarias.TextoComparavel(nome);
            if (n.Contains("piscina") || n.Contains("pool")) return null;
            if ((n.Contains("dreno") || n.Contains("drain")) &&
                (n.Contains("climat") || n.Contains("condens") || n.Contains("floreira") || n.Contains("planter") ||
                 n.Contains("ar condicionado") || (" " + n.Trim() + " ").Contains(" ac "))) return null;
            if (classe == MEPSystemClassification.Vent) return TipoTrechoSanitario.Ventilacao;
            if (n.Contains("vent")) return null;
            bool gordura = n.Contains("gord") || n.Contains("grease");
            bool servico = n.Contains("servi") || n.Contains("espum") || n.Contains("sabao") || n.Contains("laundry");
            if (gordura && servico) return null;
            if (gordura) return TipoTrechoSanitario.Gordura;
            if (servico) return TipoTrechoSanitario.Servico;
            return TipoTrechoSanitario.Esgoto;
        }
        private static bool Incompativel(string nome)
        {
            var n=nome.ToLowerInvariant();
            if (n.Contains("água fria") || n.Contains("agua fria") || n.Contains("água quente") || n.Contains("agua quente") ||
                n.Contains("potável") || n.Contains("potavel") || n.Contains("pressur") || n.Contains("water supply") ||
                n.Contains("cold water") || n.Contains("hot water") || n.Contains("incênd") || n.Contains("fire protect")) return true;
            return !UsoSanitario(n) && (n.Contains("pluv") || n.Contains("storm") || n.Contains("rainwater"));
        }

        private PerfilTuboDaPrevia PerfilDeCatalogo(TrechoSanitario t)
        {
            var classe=t.Tipo == TipoTrechoSanitario.Ventilacao ? MEPSystemClassification.Vent : MEPSystemClassification.Sanitary;
            var disponiveis = _sistemas.Where(s => s.SystemClassification == classe)
                .Where(s => !_sistemasDestino.TryGetValue(t.Tipo,out var fixo) || s.Id == fixo)
                .Select(s => new { Sistema=s, Rede=RedeDoSistema(classe, s.Name) }).ToArray();
            var dedicados = disponiveis.Where(s => s.Rede == t.Tipo).ToArray();
            var sistemas = dedicados.Length > 0 ? dedicados : disponiveis.Where(s => s.Rede == TipoTrechoSanitario.Esgoto).ToArray();
            if (sistemas.Length == 0) return null;
            var tipos=_tipos.Where(tipo => !Incompativel(tipo.Name) && (UsoSanitario(tipo.Name.ToLowerInvariant()) ||
                !_usadosEmOutrasRedes.Contains(tipo.Id.IntegerValue)) && Serve(tipo,t.DnMm) &&
                (tipo.RoutingPreferenceManager.GetNumberOfRules(RoutingPreferenceRuleGroupType.Elbows)>0 ||
                 tipo.RoutingPreferenceManager.GetNumberOfRules(RoutingPreferenceRuleGroupType.Junctions)>0)).ToArray();
            var sanitarios=tipos.Where(tipo => UsoSanitario(tipo.Name.ToLowerInvariant())).ToArray();
            if (sanitarios.Length>0) tipos=sanitarios;
            var padrao=tipos.FirstOrDefault(tipo => tipo.Id == _tipoPadrao);
            if (padrao != null) tipos=new[]{padrao};
            var opcoes=(from s in sistemas from tipo in tipos select new PerfilTuboDaPrevia(s.Sistema,tipo))
                .OrderBy(p => p.Sistema).ThenBy(p => p.Tipo).ToArray();
            if (opcoes.Length==0) return null;
            var escolhido=opcoes.Length==1 ? opcoes[0] : _escolher?.Invoke(t.Tipo,t.DnMm,opcoes);
            if (escolhido==null || !opcoes.Any(p => p.TipoId==escolhido.TipoId && p.SistemaId==escolhido.SistemaId))
            { Pendencias.Add($"{t.Tipo} DN {t.DnMm:0}: selecione um dos perfis do catálogo do projeto ({string.Join(", ",opcoes.Select(p=>p.ToString()).Take(6))})."); return null; }
            Notas.Add($"{t.Tipo} DN {t.DnMm:0}: o ensaio usa o catálogo do projeto, {escolhido}.");
            if (dedicados.Length == 0 && (t.Tipo == TipoTrechoSanitario.Gordura || t.Tipo == TipoTrechoSanitario.Servico))
                Pendencias.Add($"{t.Tipo} DN {t.DnMm:0}: confirmar o sistema sanitário geral para este ramal.");
            return escolhido;
        }

        private static HashSet<int> TubosLigados(FamilyInstance origem)
        {
            var tubos = new HashSet<int>();
            var vistos = new HashSet<int> { origem.Id.IntegerValue };
            var fila = new Queue<FamilyInstance>();
            fila.Enqueue(origem);
            while (fila.Count > 0)
            {
                var f = fila.Dequeue();
                var cm = f.MEPModel?.ConnectorManager;
                if (cm == null) continue;
                foreach (var c in cm.Connectors.Cast<Connector>().Where(c => c.Domain == Domain.DomainPiping && c.ConnectorType == ConnectorType.End && c.IsConnected))
                    foreach (var r in c.AllRefs.Cast<Connector>().Where(r => r.ConnectorType == ConnectorType.End && c.IsConnectedTo(r)))
                    {
                        if (!vistos.Add(r.Owner.Id.IntegerValue)) continue;
                        if (r.Owner is Pipe) tubos.Add(r.Owner.Id.IntegerValue);
                        else if (r.Owner is FamilyInstance junta && junta.Category?.Id.IntegerValue == (int)BuiltInCategory.OST_PipeFitting)
                            fila.Enqueue(junta);
                    }
            }
            return tubos;
        }
    }
}
