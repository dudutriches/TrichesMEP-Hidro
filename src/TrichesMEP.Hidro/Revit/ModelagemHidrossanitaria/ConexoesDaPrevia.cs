using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;
using Autodesk.Revit.DB.Plumbing;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    internal sealed class EixoTuboDaPrevia
    {
        internal int IndiceTrecho { get; }
        internal XYZ Inicio { get; }
        internal XYZ Fim { get; }
        internal int InstanciaTemporariaId { get; }
        internal int TipoId { get; }
        internal int SistemaId { get; }
        internal int NivelId { get; }
        internal bool CobertoPelaCurva { get; }

        internal EixoTuboDaPrevia(SegmentoConexaoSanitaria segmento, Pipe tubo, bool cobertoPelaCurva = false)
        {
            CobertoPelaCurva = cobertoPelaCurva;
            IndiceTrecho = segmento.IndiceOrigem;
            Inicio = segmento.Trecho.InicioMm.EmPes();
            Fim = segmento.Trecho.FimMm.EmPes();
            InstanciaTemporariaId = tubo?.Id.IntegerValue ?? -1;
            TipoId = tubo?.GetTypeId().IntegerValue ?? -1;
            SistemaId = tubo == null ? -1 : LeituraDeTubo.Sistema(tubo)?.Id.IntegerValue ?? -1;
            NivelId = tubo?.ReferenceLevel?.Id.IntegerValue ?? -1;
            if ((tubo?.Location as LocationCurve)?.Curve is Line linha)
            {
                var a = linha.GetEndPoint(0); var b = linha.GetEndPoint(1);
                if ((b-a).DotProduct(Fim-Inicio) < 0) { Inicio = b; Fim = a; }
                else { Inicio = a; Fim = b; }
            }
        }
    }

    internal sealed class ConexaoVisualDaPrevia
    {
        internal int InstanciaTemporariaId { get; }
        internal int SimboloId { get; }
        internal int NivelId { get; }
        internal string Familia { get; }
        internal string Tipo { get; }
        internal PartType Classe { get; }
        internal TipoTrechoSanitario Sistema { get; }
        internal int? PecaDoRamal { get; }
        internal IReadOnlyList<XYZ> Portas { get; }
        internal IReadOnlyList<double> DiametrosMm { get; }
        internal double? AnguloGraus { get; }
        internal GeometriaVisualFamilia Geometria { get; }
        internal ConexaoVisualDaPrevia(FamilyInstance f, TipoTrechoSanitario sistema, int? pecaDoRamal,
            GeometriaVisualFamilia geometria, ElementId nivel)
        {
            InstanciaTemporariaId = f.Id.IntegerValue;
            SimboloId = f.Symbol.Id.IntegerValue;
            NivelId = f.LevelId == ElementId.InvalidElementId ? nivel.IntegerValue : f.LevelId.IntegerValue;
            Familia = f.Symbol.FamilyName;
            Tipo = f.Symbol.Name;
            Classe = ((MechanicalFitting)f.MEPModel).PartType;
            Sistema = sistema;
            PecaDoRamal = pecaDoRamal;
            Geometria = geometria;
            var portas = ConexoesDaPrevia.PortasFisicas(f).OrderBy(p => p.Id).ToArray();
            Portas = portas.Select(p => p.Origin).ToArray();
            DiametrosMm = portas.Select(Unidades.DnMm).ToArray();
            if (Classe == PartType.Elbow && portas.Length == 2)
                AnguloGraus = 180-portas[0].CoordinateSystem.BasisZ.AngleTo(portas[1].CoordinateSystem.BasisZ)*180/Math.PI;
            else if (portas.Length == 3 && (Classe == PartType.Tee || Classe == PartType.LateralTee || Classe == PartType.Wye))
            {
                var eixos=portas.Select(p=>p.CoordinateSystem.BasisZ).ToArray();
                var pares=new[]{(A:0,B:1),(A:0,B:2),(A:1,B:2)};
                var tronco=pares.OrderByDescending(p=>eixos[p.A].AngleTo(eixos[p.B])).First();
                if (eixos[tronco.A].AngleTo(eixos[tronco.B])>175*Math.PI/180)
                {
                    var ramal=eixos[3-tronco.A-tronco.B];
                    var eixoPassagem=(eixos[tronco.A]-eixos[tronco.B]).Normalize();
                    double radianos=ramal.AngleTo(eixoPassagem);
                    AnguloGraus=Math.Min(radianos,Math.PI-radianos)*180/Math.PI;
                }
            }
        }
    }

    internal sealed class MontagemVisualDaPrevia
    {
        internal IReadOnlyList<EixoTuboDaPrevia> Tubos { get; }
        internal IReadOnlyList<ConexaoVisualDaPrevia> Conexoes { get; }
        internal IReadOnlyList<string> Pendencias { get; }
        internal IReadOnlyList<string> NotasDeCatalogo { get; }
        internal IReadOnlyList<string> DestinosConferidos { get; }
        internal IReadOnlyList<string> ImpedimentosDosDestinos { get; }
        internal IReadOnlyList<string> InterferenciasEstruturais { get; }
        internal IReadOnlyList<string> PendenciasEstruturais { get; }
        internal bool EstruturaConferida { get; }
        internal bool TemVinculoDescarregado { get; }
        internal double? FolgaMinimaComprovadaMm { get; }
        internal int EmendasRetasConferidas { get; }
        internal MontagemVisualDaPrevia(IReadOnlyList<EixoTuboDaPrevia> tubos, IReadOnlyList<ConexaoVisualDaPrevia> conexoes,
            IEnumerable<string> pendencias, IEnumerable<string> notas,IEnumerable<string> destinos,IEnumerable<string> impedimentos,VigasDaPrevia vigas,int emendasRetasConferidas)
        {
            Tubos = tubos;
            Conexoes = conexoes;
            Pendencias = pendencias.Distinct().ToArray();
            NotasDeCatalogo = notas.ToArray();
            DestinosConferidos = destinos.ToArray();
            ImpedimentosDosDestinos = impedimentos.ToArray();
            InterferenciasEstruturais = vigas.Interferencias.ToArray();
            PendenciasEstruturais = vigas.Pendencias.ToArray();
            EstruturaConferida = vigas.Concluida;
            TemVinculoDescarregado = vigas.TemVinculoDescarregado;
            FolgaMinimaComprovadaMm = vigas.FolgaMm;
            EmendasRetasConferidas = emendasRetasConferidas;
        }

        internal IEnumerable<string> TodosOsAvisos =>
            Pendencias.Concat(ImpedimentosDosDestinos).Concat(InterferenciasEstruturais).Concat(PendenciasEstruturais);

        /// <summary>As chegadas que o ensaio não alcançou. O texto de cada conferida começa pelo nome do destino.</summary>
        internal string EncaixesSemConferencia(IReadOnlyList<DestinoSanitario> destinos)
        {
            var faltam = destinos.Select(DestinosDeDescarga.Nome).Where(nome => !DestinosConferidos.Any(c => c.StartsWith(nome, StringComparison.Ordinal))).ToArray();
            return $"Faltou conferir o encaixe {(faltam.Length == 1 ? "da chegada" : "das chegadas")} {string.Join(" e ", faltam)}.";
        }

        /// <summary>O que deixa a situação em vermelho na barra.</summary>
        internal bool PedeAtencao(AlternativaSanitaria rede) => rede.FaltaDeQueda != null || rede.AvisosDeTuboIngreme.Count > 0 ||
            InterferenciasEstruturais.Count > 0 || ImpedimentosDosDestinos.Count > 0;

        internal bool Impedida(ImplantacaoSanitaria opcao) => Impede(InterferenciasEstruturais.Count, ImpedimentosDosDestinos.Count,
            Pendencias.Count, DestinosConferidos.Count, opcao.Rede.DestinosAtendidos.Count);

        /// <summary>A regra da alternativa recusada, numa só função: a captura a usa antes de existir a montagem.</summary>
        internal static bool Impede(int interferencias, int impedimentos, int pendencias, int destinosConferidos, int destinosAtendidos) =>
            interferencias > 0 || impedimentos > 0 || pendencias > 0 || destinosConferidos < destinosAtendidos;
    }

    internal static class ConexoesDaPrevia
    {
        internal static MontagemVisualDaPrevia Capturar(Document doc, View vista, ImplantacaoSanitaria opcao)
            => CapturarComEscolha(doc,vista,opcao,null);

        internal static MontagemVisualDaPrevia CapturarComEscolha(Document doc, View vista, ImplantacaoSanitaria opcao,
            Func<TipoTrechoSanitario, double, IReadOnlyList<PerfilTuboDaPrevia>, PerfilTuboDaPrevia> escolher,
            bool capturarVisuaisSeImpedida = true)
            => new Ensaio(doc, vista, opcao).Executar(escolher, capturarVisuaisSeImpedida);

        // Cada alternativa tem seu próprio conjunto de elementos temporários, válido só até a reversão do grupo.
        private sealed class Ensaio
        {
            private readonly Document _doc;
            private readonly View _vista;
            private readonly ImplantacaoSanitaria _opcao;
            private readonly TopologiaConexoesSanitarias _topologia;
            private readonly Pipe[] _tubos;
            private readonly List<string> _problemas;
            private readonly List<string> _notas = new List<string>();
            private readonly List<string> _destinos = new List<string>();
            private readonly List<string> _impedimentos = new List<string>();
            private readonly VigasDaPrevia _vigas = new VigasDaPrevia();
            private readonly List<ConexaoVisualDaPrevia> _visuais = new List<ConexaoVisualDaPrevia>();
            private readonly HashSet<int> _cobertosPelaCurva = new HashSet<int>();
            private readonly Dictionary<int, (TipoTrechoSanitario Rede, int? Origem)> _familias = new Dictionary<int, (TipoTrechoSanitario, int?)>();
            private readonly Dictionary<int, double> _angulosEsperados = new Dictionary<int, double>();
            private readonly Dictionary<int, List<int>> _inflexoesAjustadas = new Dictionary<int, List<int>>();
            private HashSet<int> _curvasDeVentilacao = new HashSet<int>();
            private Dictionary<NoConexaoSanitaria, List<int>> _preMontadas = new Dictionary<NoConexaoSanitaria, List<int>>();
            private Dictionary<NoConexaoSanitaria, (DestinoSanitario Destino, int Fim, int Montante, Pipe Receptor)> _terminais;
            private (ElementId Sistema, ElementId Tipo)?[] _perfis;
            private TiposDeTuboDaPrevia _catalogo;
            private Action _conferirReducaoFinal;
            private int _emendasConferidas;

            internal Ensaio(Document doc, View vista, ImplantacaoSanitaria opcao)
            {
                _doc = doc;
                _vista = vista;
                _opcao = opcao;
                _topologia = TopologiaConexoesSanitarias.Analisar(opcao.Rede.Trechos);
                _problemas = _topologia.Pendencias.ToList();
                _tubos = new Pipe[_topologia.Segmentos.Count];
            }

            internal MontagemVisualDaPrevia Executar(
                Func<TipoTrechoSanitario, double, IReadOnlyList<PerfilTuboDaPrevia>, PerfilTuboDaPrevia> escolher,
                bool capturarVisuaisSeImpedida)
            {
                if (_topologia.Segmentos.Count == 0) return Resultado();
                if (_doc.IsReadOnly || _doc.IsModifiable)
                {
                    _problemas.Add("Conexões sem ensaio. O documento precisa permitir uma transação temporária independente.");
                    return Resultado();
                }
                _catalogo = new TiposDeTuboDaPrevia(_doc, _vista, _opcao, escolher);
                if (_catalogo.Nivel == null) { _problemas.Add("Falta o nível de referência para ensaiar as conexões."); return Resultado(); }

                using (var grupo = new TransactionGroup(_doc, "One Click · ensaio de conexões"))
                {
                    if (grupo.Start() != TransactionStatus.Started)
                    { _problemas.Add("O Revit recusou o início do ensaio de conexões."); return Resultado(); }
                    try
                    {
                        CriarTubosTemporarios();
                        if (!PrepararConexoesMedidas()) return Resultado();
                        MontarNos();
                        EnsaiarEmendasRetas();
                        // A ligação recalcula a rede existente. Na busca interativa, só vale o custo se o ramal passou.
                        if (capturarVisuaisSeImpedida || _problemas.Count == 0 && _catalogo.Pendencias.Count == 0)
                        {
                            EnsaiarDestinos();
                            ConferirMontagem();
                            CapturarVisuais(capturarVisuaisSeImpedida);
                        }
                        _problemas.AddRange(_catalogo.Pendencias);
                        _notas.AddRange(_catalogo.Notas);
                        return Resultado();
                    }
                    finally
                    {
                        if (grupo.RollBack() != TransactionStatus.RolledBack)
                            throw new InvalidOperationException("O Revit não confirmou a reversão do ensaio de conexões.");
                    }
                }
            }

            private MontagemVisualDaPrevia Resultado() => new MontagemVisualDaPrevia(
                _topologia.Segmentos.Select((s, i) => new EixoTuboDaPrevia(s, _tubos[i], _cobertosPelaCurva.Contains(i))).ToArray(),
                _visuais, _problemas, _notas, _destinos, _impedimentos, _vigas, _emendasConferidas);

            private void CriarTubosTemporarios()
            {
                // A ligação ao destino explícito só ocorre depois de montar os ramais, dentro deste grupo reversível.
                _terminais = CurvaNaBocaDoColetor.Candidatas(_doc, _opcao.Rede.DestinosAtendidos, _topologia);
                var eixosDosJoelhos = new HashSet<int>(_terminais.Values.Select(t => t.Fim));
                _perfis = _topologia.Segmentos.Select(s => _catalogo.Escolher(s.Trecho)).ToArray();
                var indices = new List<int>();
                for (int i = 0; i < _tubos.Length; i++)
                {
                    var trecho = _topologia.Segmentos[i].Trecho;
                    if (eixosDosJoelhos.Contains(i)) continue;
                    if (_perfis[i].HasValue) indices.Add(i);
                    else
                        _problemas.Add($"{trecho.Tipo} DN {trecho.DnMm:0}: falta no projeto um tipo de tubo com segmento e diâmetro aplicáveis.");
                }
                // Os tubos ainda são independentes. Se o Revit rejeitar o lote, isole o trecho recusado.
                if (indices.Count > 0 && CriarTubos(indices) != null)
                    foreach (int i in indices)
                    {
                        string falha = CriarTubos(new[] { i });
                        if (falha == null) continue;
                        _tubos[i] = null;
                        var trecho = _topologia.Segmentos[i].Trecho;
                        _problemas.Add($"{trecho.Tipo} DN {trecho.DnMm:0}: {falha}");
                    }
            }

            private string CriarTubos(IReadOnlyList<int> lote) => Transacao(_doc, "Criar tubos temporários", () =>
            {
                foreach (int i in lote)
                {
                    var trecho = _topologia.Segmentos[i].Trecho;
                    var perfil = _perfis[i].Value;
                    _tubos[i] = Pipe.Create(_doc, perfil.Sistema, perfil.Tipo, _catalogo.Nivel.Id, trecho.InicioMm.EmPes(), trecho.FimMm.EmPes());
                    var diametro = _tubos[i].get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM);
                    if (!diametro.Set(trecho.DnMm / Medida.MmPorPe)) throw new InvalidOperationException("Diâmetro recusado pelo tipo do tubo.");
                }
                _doc.Regenerate();
                foreach (int i in lote)
                    if (Math.Abs(_tubos[i].Diameter * Medida.MmPorPe - _topologia.Segmentos[i].Trecho.DnMm) > 0.5)
                        throw new InvalidOperationException("Diâmetro diferente do planejado.");
            });

            private bool PrepararConexoesMedidas()
            {
                if (_opcao.Rede.Trechos.Any(t => t.JuncaoMedida != null))
                {
                    Dictionary<NoConexaoSanitaria, List<int>> laterais = null;
                    string falha = Transacao(_doc, "Montar as bocas medidas da junção lateral", () =>
                        laterais = MontagemLateralMedida.Preparar(_doc, _opcao, _topologia, _tubos, out _curvasDeVentilacao));
                    if (falha != null || laterais == null || laterais.Count == 0)
                    {
                        _problemas.Add("Junção lateral medida sem montagem física. " + falha);
                        return false;
                    }
                    _preMontadas = laterais;
                }
                if (!_topologia.Segmentos.Any(s => s.Trecho.ReducaoExcentricaMedida)) return true;
                var recusas = new List<string>();
                foreach (var posicao in ReducaoExcentricaDaCaixa.Posicoes())
                {
                    Dictionary<NoConexaoSanitaria, List<int>> montadas = null;
                    string resumo = null;
                    string falha = Transacao(_doc, "Orientar a redução excêntrica e montar o ramal da caixa", () =>
                        montadas = ReducaoExcentricaDaCaixa.Preparar(_doc, _topologia, _tubos, posicao.Recuo, posicao.Giro,
                            posicao.AvancoDn, posicao.InverterJoelho, out resumo, out _conferirReducaoFinal));
                    if (falha == null && montadas != null && montadas.Count != 0)
                    {
                        foreach (var par in montadas) _preMontadas[par.Key] = par.Value;
                        _notas.Add(resumo);
                        return true;
                    }
                    if (falha != null && !recusas.Contains(falha)) recusas.Add(falha);
                }
                _problemas.Add("Redução excêntrica sem montagem física. " + string.Join(" ", recusas));
                return false;
            }

            private void MontarNos()
            {
                int fimDoLote = 0;
                // Só ligar ao tubo existente depois de os outros encaixes terem aparado os ramais.
                var nos = _terminais.Count == 0 ? _topologia.Nos : _topologia.Nos.OrderBy(n => _terminais.ContainsKey(n)).ToArray();
                for (int iNo = 0; iNo < nos.Count; iNo++)
                {
                    var no = nos[iNo];
                    if (_preMontadas.TryGetValue(no, out var montadasAntes))
                    { Registrar(no, montadasAntes); continue; }
                    if (TentarJoelhoDireto(no)) continue;

                    // Joelho e transição só admitem uma tentativa. Ensaiar os consecutivos em
                    // ordem; se qualquer encaixe falhar, reproduzir o diagnóstico nó a nó.
                    if (iNo >= fimDoLote && no.Portas.Count == 2)
                    {
                        fimDoLote = iNo;
                        while (fimDoLote < nos.Count && !_terminais.ContainsKey(nos[fimDoLote]) && !_preMontadas.ContainsKey(nos[fimDoLote]) && nos[fimDoLote].Portas.Count == 2 &&
                            nos[fimDoLote].Portas.All(p => _tubos[p.IndiceSegmento] != null)) fimDoLote++;
                        if (fimDoLote - iNo >= 2 && MontarLote(nos, iNo, fimDoLote))
                        {
                            iNo = fimDoLote - 1;
                            continue;
                        }
                    }
                    MontarNo(no);
                }
            }

            private bool TentarJoelhoDireto(NoConexaoSanitaria no)
            {
                if (!_terminais.TryGetValue(no, out var terminal) || _tubos[terminal.Montante] == null) return false;
                FamilyInstance joelho = null;
                string falhaDireta = Transacao(_doc, "Ensaiar joelho na boca do coletor", () =>
                {
                    joelho = CurvaNaBocaDoColetor.Ligar(_doc, _tubos[terminal.Montante], terminal.Receptor,
                        terminal.Destino, no.PontoMm.EmPes());
                    ConferirDeclividade(_tubos[terminal.Montante], _topologia.Segmentos[terminal.Montante]);
                });
                if (falhaDireta == null)
                {
                    _cobertosPelaCurva.Add(terminal.Fim);
                    Registrar(no, new List<int> { joelho.Id.IntegerValue });
                    return true;
                }
                _notas.Add("Ensaio do joelho direto na boca do coletor: " + falhaDireta);
                if (_perfis[terminal.Fim].HasValue && CriarTubos(new[] { terminal.Fim }) != null) _tubos[terminal.Fim] = null;
                return false;
            }

            private bool MontarLote(IReadOnlyList<NoConexaoSanitaria> nos, int iNo, int fimDoLote)
            {
                var conexoes = new List<List<int>>();
                string falha = Transacao(_doc, "Ensaiar conexões de roteamento", () =>
                {
                    // Uma regeneração para o lote de duas portas. Se o aparo mudar um encaixe, repetir nó a nó.
                    var criadas = new FamilyInstance[fimDoLote - iNo];
                    for (int k = iNo; k < fimDoLote; k++)
                        criadas[k - iNo] = CriarConexao(_doc, nos[k], Adjacentes(nos[k]), null);
                    _doc.Regenerate();
                    for (int k = iNo; k < fimDoLote; k++)
                        conexoes.Add(ConferirConexao(criadas[k - iNo], _topologia, nos[k], Adjacentes(nos[k])));
                });
                if (falha != null) return false;
                for (int k = iNo; k < fimDoLote; k++) Registrar(nos[k], conexoes[k - iNo]);
                return true;
            }

            private void MontarNo(NoConexaoSanitaria no)
            {
                var adjacentes = Adjacentes(no);
                string local = $"{no.Tipo} DN {string.Join("/", no.Portas.Select(p => p.DnMm.ToString("0")))} a {no.AnguloGraus:0.#}°";
                if (adjacentes.Any(t => t == null)) { _problemas.Add(local + " sem ensaio por falta de tubo compatível."); return; }
                List<int> ids = null;
                string ultimaFalha = null;
                string falhaExemplar = null;
                var tentativas = no.Portas.Count == 3 ? JuncaoTemporaria.Tentativas(_doc, no, adjacentes) : new[] { new TentativaJuncao() };
                foreach (var tentativa in tentativas)
                {
                    List<int> criadas = null;
                    int? inflexao = null;
                    ultimaFalha = Transacao(_doc, "Ensaiar conexão de roteamento",
                        () => criadas = MontarConexao(_doc, _topologia, no, adjacentes, tentativa, _tubos, out inflexao));
                    if (tentativa.UsarExemplar && falhaExemplar == null) falhaExemplar = ultimaFalha;
                    if (ultimaFalha == null)
                    {
                        ids = criadas;
                        if (inflexao.HasValue) _inflexoesAjustadas[inflexao.Value] = criadas;
                        break;
                    }
                }
                if (ids == null)
                {
                    _problemas.Add(local + " sem encaixe nas preferências e folgas do projeto. " + ultimaFalha +
                        (falhaExemplar != null && falhaExemplar != ultimaFalha ? " Ensaio com exemplar: " + falhaExemplar : ""));
                    return;
                }
                Registrar(no, ids);
            }

            private Pipe[] Adjacentes(NoConexaoSanitaria no) => no.Portas.Select(p => _tubos[p.IndiceSegmento]).ToArray();

            private void Registrar(NoConexaoSanitaria no, List<int> ids)
            {
                var rede = _topologia.Segmentos[no.Portas[0].IndiceSegmento].Trecho.Tipo;
                var origens = no.Portas.Select(p => _topologia.Segmentos[p.IndiceSegmento].Trecho.PecaId).Distinct().ToArray();
                foreach (int id in ids)
                {
                    _familias[id] = (_curvasDeVentilacao.Contains(id) ? TipoTrechoSanitario.Ventilacao : rede,
                        origens.Length == 1 ? origens[0] : null);
                    if (no.Tipo == TipoConexaoSanitaria.Joelho && _doc.GetElement(new ElementId(id)) is FamilyInstance f &&
                        f.MEPModel is MechanicalFitting mecanica && mecanica.PartType == PartType.Elbow) _angulosEsperados[id] = no.AnguloGraus;
                }
            }

            private void EnsaiarEmendasRetas()
            {
                if (_topologia.EmendasRetas.Count == 0) return;
                var conexoesDasEmendas = new List<(int Id, TipoTrechoSanitario Tipo, int? Peca)>();
                string falha = Transacao(_doc, "Ensaiar emendas retas", () =>
                {
                    foreach (var emenda in _topologia.EmendasRetas)
                    {
                        var a = emenda.Montante; var b = emenda.Jusante;
                        var id = EmendasRetasDaPrevia.Ensaiar(_doc, _topologia, _tubos, a, b, true);
                        if (id.HasValue)
                        {
                            var entrada = _topologia.Segmentos[a.IndiceSegmento].Trecho;
                            var saida = _topologia.Segmentos[b.IndiceSegmento].Trecho;
                            conexoesDasEmendas.Add((id.Value, entrada.Tipo, entrada.PecaId == saida.PecaId ? entrada.PecaId : null));
                        }
                    }
                });
                if (falha != null) _problemas.Add("Emenda sem montagem física. " + falha);
                else foreach (var emenda in conexoesDasEmendas)
                        if (!_familias.ContainsKey(emenda.Id)) _familias.Add(emenda.Id, (emenda.Tipo, emenda.Peca));
            }

            private void EnsaiarDestinos()
            {
                foreach (var d in _opcao.Rede.DestinosAtendidos)
                {
                    string local = DestinosDeDescarga.Nome(d);
                    var ponto = d.PontoMm.EmPes();
                    var finais = Enumerable.Range(0, _tubos.Length).Where(i => _topologia.Segmentos[i].Trecho.Tipo == d.Rede &&
                        _topologia.Segmentos[i].Trecho.FimMm.EmPes().DistanceTo(ponto) < 0.5 / Medida.MmPorPe).ToArray();
                    if (finais.Length == 1 && _cobertosPelaCurva.Contains(finais[0]))
                    { _destinos.Add(local + " · joelho ligado à boca do tubo"); continue; }
                    if (finais.Length != 1 || _tubos[finais[0]] == null)
                    { _impedimentos.Add(local + ": falta o tubo para ensaiar a chegada."); continue; }
                    int fim = finais[0];
                    FamilyInstance luva = null;
                    double aparoMm = 0;
                    string erro = Transacao(_doc, "Ensaiar chegada ao destino", () =>
                    {
                        luva = DestinosDeDescarga.Ligar(_doc, _tubos[fim], d, out aparoMm);
                        ConferirDeclividade(_tubos[fim], _topologia.Segmentos[fim]);
                    });
                    if (erro != null)
                    {
                        var grupoDestino = _doc.GetElement(new ElementId(d.ElementoId))?.GroupId;
                        if (grupoDestino != null && grupoDestino != ElementId.InvalidElementId &&
                            (erro.IndexOf("grupo", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             erro.IndexOf("group", StringComparison.OrdinalIgnoreCase) >= 0))
                            erro = $"O Revit impediu a ligação no grupo {grupoDestino.IntegerValue}. {erro}";
                        _impedimentos.Add(local + ": " + erro);
                    }
                    else
                    {
                        if (luva != null) _familias[luva.Id.IntegerValue] = (d.Rede, _topologia.Segmentos[fim].Trecho.PecaId);
                        _destinos.Add(aparoMm > 0 ? $"{local} · aparo no tubo receptor para a luva: {aparoMm:0.#} mm" : local);
                    }
                }
            }

            private void ConferirMontagem()
            {
                // Um encaixe posterior pode reajustar um tubo que já havia sido conferido no nó anterior.
                for (int i = 0; i < _tubos.Length; i++)
                {
                    if (_tubos[i] == null) continue;
                    try { ConferirDeclividade(_tubos[i], _topologia.Segmentos[i]); }
                    catch (InvalidOperationException e)
                    {
                        string problema = "Declividade após a montagem completa. " + e.Message;
                        if (!_problemas.Contains(problema)) _problemas.Add(problema);
                    }
                }
                foreach (var emenda in _topologia.EmendasRetas)
                {
                    try
                    {
                        EmendasRetasDaPrevia.Ensaiar(_doc, _topologia, _tubos, emenda.Montante, emenda.Jusante, false);
                        _emendasConferidas++;
                    }
                    catch (Exception e) when (e is InvalidOperationException || e is Autodesk.Revit.Exceptions.ApplicationException)
                    { _problemas.Add("Emenda após a montagem completa. " + e.Message); }
                }
                foreach (var joelho in _angulosEsperados)
                {
                    var familia = (FamilyInstance)_doc.GetElement(new ElementId(joelho.Key));
                    try { ConferirAnguloDoJoelho(familia, joelho.Value); }
                    catch (InvalidOperationException e) { _problemas.Add("Ângulo após a montagem completa. " + e.Message); }
                }
                foreach (var par in _inflexoesAjustadas)
                {
                    try { InflexaoDaVentilacao.ConferirCorpos(_doc, _tubos[par.Key], _topologia.Segmentos[par.Key], par.Value); }
                    catch (Exception e) when (e is InvalidOperationException || e is Autodesk.Revit.Exceptions.ApplicationException)
                    { _problemas.Add("Inflexão de ventilação após a montagem completa. " + e.Message); }
                }
                if (_conferirReducaoFinal != null)
                {
                    try { _conferirReducaoFinal(); }
                    catch (Exception e) when (e is InvalidOperationException || e is Autodesk.Revit.Exceptions.ApplicationException)
                    { _problemas.Add("Sólidos após a montagem completa. " + e.Message); }
                }
                if (_problemas.Count == 0 && _impedimentos.Count == 0)
                    for (int i = 0; i < _tubos.Length; i++)
                    {
                        if (_topologia.Segmentos[i].Trecho.SaidaVentilacao == SaidaDeVentilacao.Original) continue;
                        try { SaidasDeVentilacaoDaPrevia.Conferir(_doc, _topologia, _tubos, i); }
                        catch (Exception e) when (e is InvalidOperationException || e is Autodesk.Revit.Exceptions.ApplicationException)
                        { _problemas.Add("Saída da alça de ventilação. " + e.Message); }
                    }
                var elementos = _tubos.Where(t => t != null).Cast<Element>().Concat(_familias.Keys.Select(i => _doc.GetElement(new ElementId(i))));
                _vigas.Conferir(_doc, elementos, _opcao.Pecas.Select(p => p.Id), _vista, _problemas.Count == 0 && _impedimentos.Count == 0);
            }

            private void CapturarVisuais(bool capturarVisuaisSeImpedida)
            {
                // Alternativa já recusada não é desenhada na busca interativa: poupa a cópia da vista e a exportação (~1,5 s no Revit).
                bool jaImpedida = MontagemVisualDaPrevia.Impede(_vigas.Interferencias.Count, _impedimentos.Count,
                    _problemas.Count + _catalogo.Pendencias.Count, _destinos.Count, _opcao.Rede.DestinosAtendidos.Count);
                if (_familias.Count == 0 || (!capturarVisuaisSeImpedida && jaImpedida)) return;
                var copia = CopiaFechada(_doc, _vista);
                if (copia == null) _notas.Add("Conexões desenhadas pelo corpo físico: o Revit não duplicou a vista para a captura.");
                IReadOnlyDictionary<int, GeometriaVisualFamilia> geometrias = copia == null
                    ? new Dictionary<int, GeometriaVisualFamilia>() : GeometriaVisualFamilia.Capturar(_doc, copia, _familias.Keys);
                foreach (var item in _familias)
                {
                    var f = (FamilyInstance)_doc.GetElement(new ElementId(item.Key));
                    if (!geometrias.TryGetValue(item.Key, out var g)) g = GeometriaVisualFamilia.CorpoFisicoDaConexao(f);
                    if (g != null) _visuais.Add(new ConexaoVisualDaPrevia(f, item.Value.Rede, item.Value.Origem, g, _catalogo.Nivel.Id));
                    else _problemas.Add($"{f.Symbol.FamilyName} · {f.Symbol.Name} sem representação disponível nesta vista ou no corpo físico.");
                }
            }
        }

        // A exportação da vista aberta na tela levou 15 min com o tê inclinado a 45° (diário do Revit, 24/11/2026), e a
        // mesma exportação numa vista fechada leva cerca de 1 s. A cópia nasce dentro do grupo do ensaio e some na reversão.
        // Sem cópia devolve null, para a captura nunca voltar à vista aberta.
        private static View CopiaFechada(Document doc, View vista)
        {
            if (!vista.CanViewBeDuplicated(ViewDuplicateOption.Duplicate)) return null;
            View copia = null;
            var falha = Transacao(doc, "One Click · cópia da vista para a captura",
                () => copia = doc.GetElement(vista.Duplicate(ViewDuplicateOption.Duplicate)) as View);
            return falha == null && copia != null && copia.IsValidObject ? copia : null;
        }

        private static FamilyInstance CriarConexao(Document doc, NoConexaoSanitaria no, Pipe[] adjacentes, TentativaJuncao tentativa)
        {
            var ponto = no.PontoMm.EmPes();
            var portas = adjacentes.Select(t => Ponta(t,ponto)).ToArray();
            if (portas.Any(c => c.IsConnected)) throw new InvalidOperationException("O comprimento livre não comporta outra bolsa.");
            switch (no.Tipo)
            {
                case TipoConexaoSanitaria.Joelho: return doc.Create.NewElbowFitting(portas[0],portas[1]);
                case TipoConexaoSanitaria.Transicao: return doc.Create.NewTransitionFitting(portas[0],portas[1]);
                default: return JuncaoTemporaria.Criar(doc,adjacentes,no,tentativa);
            }
        }

        private static List<int> ConferirConexao(FamilyInstance conexao, TopologiaConexoesSanitarias topologia,
            NoConexaoSanitaria no, Pipe[] adjacentes)
        {
            var ids = ConferirLigacoes(conexao,adjacentes);
            for (int i=0; i<adjacentes.Length; i++)
                ConferirDeclividade(adjacentes[i],topologia.Segmentos[no.Portas[i].IndiceSegmento]);
            if (no.Tipo == TipoConexaoSanitaria.Joelho) ConferirAnguloDoJoelho(conexao,no.AnguloGraus);
            return ids;
        }

        private static List<int> MontarConexao(Document doc,TopologiaConexoesSanitarias topologia,NoConexaoSanitaria no,
            Pipe[] adjacentes,TentativaJuncao tentativa, Pipe[] tubos,out int? inflexaoAjustada)
        {
            inflexaoAjustada=null;
            var conexao = CriarConexao(doc, no, adjacentes, tentativa);
            doc.Regenerate();
            var ids = ConferirConexao(conexao, topologia, no, adjacentes);
            if (no.Ventilacao && no.Portas.Count==3)
            {
                var ponto = no.PontoMm.EmPes();
                // Uma bucha excêntrica na tomada pode deslocar o eixo do ar e inviabilizar a próxima curva.
                foreach (var ar in no.Portas.Where(p=>topologia.Segmentos[p.IndiceSegmento].Trecho.Tipo==TipoTrechoSanitario.Ventilacao))
                {
                    var curva=topologia.Nos.FirstOrDefault(n=>n.Tipo==TipoConexaoSanitaria.Joelho && n.Portas.Any(p=>p.IndiceSegmento==ar.IndiceSegmento && p.NoInicio!=ar.NoInicio));
                    if (curva==null || curva.Portas.Any(p=>tubos[p.IndiceSegmento]==null)) continue;
                    var raios=curva.Portas.Select(p=>
                    {
                        var eixo=new EixoTuboDaPrevia(topologia.Segmentos[p.IndiceSegmento],tubos[p.IndiceSegmento]);
                        return p.NoInicio ? eixo.Fim-eixo.Inicio : eixo.Inicio-eixo.Fim;
                    }).ToArray();
                    double necessario=180-raios[0].AngleTo(raios[1])*180/Math.PI;
                    if (Math.Abs(necessario-curva.AnguloGraus)>1)
                    {
                        if (!InflexaoDaVentilacao.Ajustar(doc,topologia,tubos,ar,curva,adjacentes))
                            throw new InvalidOperationException($"A tomada desloca o tubo de ventilação e exigiria uma curva de {necessario:0.#}° no lugar de {curva.AnguloGraus:0.#}°.");
                        inflexaoAjustada=ar.IndiceSegmento;
                        ids=ConferirLigacoes(conexao,adjacentes);
                        InflexaoDaVentilacao.ConferirConjuntos(doc,ids);
                    }
                }
                // A saída da alça confere os corpos do tê e da cadeia da boca de ar só depois de montar tudo (SaidasDeVentilacaoDaPrevia).
                // A mesma conferência aqui, com o mesmo conjunto e a mesma ordem (menos o joelho de 45° da alça inclinada, que ainda não
                // existe), faz a busca seguir para a próxima tentativa: no Urbitá #20, pelo topo, ficava o Te_Juncao com redução excêntrica
                // (194,3 mm³) no lugar do Te 100×50, que passa.
                if (inflexaoAjustada==null)
                    foreach (var ar in no.Portas.Where(p=>topologia.Segmentos[p.IndiceSegmento].Trecho.SaidaVentilacao!=SaidaDeVentilacao.Original))
                    {
                        var conjunto=new List<int>();
                        SaidasDeVentilacaoDaPrevia.ChegarAoTe(Ponta(tubos[ar.IndiceSegmento],ponto),conjunto);
                        InflexaoDaVentilacao.ConferirConjuntos(doc,conjunto);
                    }
            }
            return ids;
        }

        internal static void ConferirAnguloDoJoelho(FamilyInstance conexao,double previsto,double tolerancia=1)
        {
            var bocas=PortasFisicas(conexao).ToArray();
            double graus=180-bocas[0].CoordinateSystem.BasisZ.AngleTo(bocas[1].CoordinateSystem.BasisZ)*180/Math.PI;
            if (Math.Abs(graus-previsto)>tolerancia) throw new InvalidOperationException($"O ângulo montado, {graus:0.#}°, divergiu do eixo proposto de {previsto:0.#}°.");
        }

        internal static IEnumerable<Connector> PortasFisicas(FamilyInstance f) =>
            f.MEPModel.ConnectorManager.Connectors.Cast<Connector>().Where(c => c.ConnectorType == ConnectorType.End && c.Domain == Domain.DomainPiping);

        internal static Connector Ponta(Pipe tubo,XYZ ponto) => tubo.ConnectorManager.Connectors.Cast<Connector>()
            .Where(c => c.ConnectorType == ConnectorType.End).OrderBy(c => c.Origin.DistanceTo(ponto)).First();

        internal static void ConferirDeclividade(Pipe tubo, SegmentoConexaoSanitaria segmento)
        {
            var eixo = new EixoTuboDaPrevia(segmento, tubo);
            var delta = (eixo.Fim - eixo.Inicio) * Medida.MmPorPe;
            var t = segmento.Trecho;
            double distancia = Math.Sqrt(delta.X * delta.X + delta.Y * delta.Y);
            bool ventilacao = t.Tipo == TipoTrechoSanitario.Ventilacao;
            double desnivel = ventilacao ? delta.Z : -delta.Z;
            double minimo = ventilacao ? 1 : DeclividadeRamal.MinimoUsual(t.DnMm);
            // As bolsas aparadas podem diferir dos eixos analíticos em frações de micrômetro.
            const double toleranciaCotaMm = 0.001;
            if (desnivel <= 0 || desnivel + toleranciaCotaMm < distancia * minimo / 100)
            {
                string medida = distancia > .001 ? $" O tubo aparado tem {desnivel*100/distancia:0.###}% em {distancia:0.##} mm horizontais." : "";
                throw new InvalidOperationException($"O encaixe altera a inclinação do trecho {t.Tipo} DN {t.DnMm:0} abaixo de {minimo:0.#}% no sentido previsto.{medida}");
            }
        }

        // Um tê redutor pode incluir transições distintas, criadas pelo próprio Revit.
        internal static List<int> ConferirLigacoes(FamilyInstance primeira, Pipe[] esperados)
        {
            if (primeira == null) throw new InvalidOperationException("O roteamento não produziu a conexão.");
            var rede = new HashSet<int>();
            var tubos = new HashSet<int>();
            var fila = new Queue<FamilyInstance>();
            fila.Enqueue(primeira);
            while (fila.Count != 0)
            {
                var f = fila.Dequeue();
                if (!rede.Add(f.Id.IntegerValue)) continue;
                foreach (var porta in PortasFisicas(f))
                {
                    var refs = porta.AllRefs.Cast<Connector>().Where(c => c.ConnectorType == ConnectorType.End &&
                        c.Owner.Id != f.Id && porta.IsConnected && porta.IsConnectedTo(c)).ToArray();
                    if (refs.Length != 1 || porta.Origin.DistanceTo(refs[0].Origin)*Medida.MmPorPe > 0.5 ||
                        Math.Abs(Unidades.DnMm(porta)-Unidades.DnMm(refs[0])) > 0.5)
                        throw new InvalidOperationException("Uma das bocas da conexão ficou sem encaixe físico.");
                    var dono = refs[0].Owner;
                    if (dono is Pipe) tubos.Add(dono.Id.IntegerValue);
                    else if (dono is FamilyInstance junta && junta.MEPModel is MechanicalFitting) fila.Enqueue(junta);
                    else throw new InvalidOperationException("A montagem alcançou um elemento externo ao ensaio.");
                }
            }
            if (!tubos.SetEquals(esperados.Select(t => t.Id.IntegerValue)))
                throw new InvalidOperationException("A conexão não reuniu exatamente os tubos previstos.");
            return rede.ToList();
        }

        internal static string Transacao(Document doc,string nome,Action executar)
        {
            using (var tx = new Transaction(doc,nome))
            {
                if (tx.Start() != TransactionStatus.Started) return "O Revit recusou a transação temporária.";
                var falhas = new Falhas();
                using (var op = tx.GetFailureHandlingOptions())
                    tx.SetFailureHandlingOptions(op.SetFailuresPreprocessor(falhas).SetClearAfterRollback(true));
                try
                {
                    executar();
                    return tx.Commit() == TransactionStatus.Committed ? null : falhas.Motivo ?? "O Revit reverteu a montagem.";
                }
                catch (Exception e) when (e is Autodesk.Revit.Exceptions.ApplicationException || e is InvalidOperationException || e is ArgumentException)
                {
                    if (tx.GetStatus() == TransactionStatus.Started) tx.RollBack();
                    return e.Message.IndexOf("failed to insert tee",StringComparison.OrdinalIgnoreCase)>=0
                        ? "O Revit não conseguiu inserir o tê nas bocas disponíveis." : e.Message;
                }
            }
        }

        internal sealed class Falhas : IFailuresPreprocessor
        {
            internal string Motivo { get; private set; }
            public FailureProcessingResult PreprocessFailures(FailuresAccessor acesso)
            {
                foreach (var erro in acesso.GetFailureMessages())
                {
                    if (erro.GetSeverity() == FailureSeverity.Warning) acesso.DeleteWarning(erro);
                    else { Motivo = erro.GetDescriptionText(); return FailureProcessingResult.ProceedWithRollBack; }
                }
                return FailureProcessingResult.Continue;
            }
        }
    }
}
