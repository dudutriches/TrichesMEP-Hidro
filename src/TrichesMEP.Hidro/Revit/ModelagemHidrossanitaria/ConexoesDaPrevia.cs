using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;
using Autodesk.Revit.DB.Plumbing;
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

        internal EixoTuboDaPrevia(SegmentoConexaoSanitaria segmento, Pipe tubo)
        {
            IndiceTrecho = segmento.IndiceOrigem;
            Inicio = segmento.Trecho.InicioMm.EmPes();
            Fim = segmento.Trecho.FimMm.EmPes();
            InstanciaTemporariaId = tubo?.Id.IntegerValue ?? -1;
            TipoId = tubo?.GetTypeId().IntegerValue ?? -1;
            SistemaId = tubo == null ? -1 : MontadorRamal.Sistema(tubo)?.Id.IntegerValue ?? -1;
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
            DiametrosMm = portas.Select(MontadorRamal.DnMm).ToArray();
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
        internal double? FolgaMinimaComprovadaMm { get; }
        internal MontagemVisualDaPrevia(IReadOnlyList<EixoTuboDaPrevia> tubos, IReadOnlyList<ConexaoVisualDaPrevia> conexoes,
            IEnumerable<string> pendencias, IEnumerable<string> notas,IEnumerable<string> destinos,IEnumerable<string> impedimentos,VigasDaPrevia vigas)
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
            FolgaMinimaComprovadaMm = vigas.FolgaMm;
        }
    }

    internal static class ConexoesDaPrevia
    {
        internal static MontagemVisualDaPrevia Capturar(Document doc, View vista, ImplantacaoSanitaria opcao)
            => CapturarComEscolha(doc,vista,opcao,null);

        internal static MontagemVisualDaPrevia CapturarComEscolha(Document doc, View vista, ImplantacaoSanitaria opcao,
            Func<TipoTrechoSanitario,double,IReadOnlyList<PerfilTuboDaPrevia>,PerfilTuboDaPrevia> escolher)
        {
            var topologia = TopologiaConexoesSanitarias.Analisar(opcao.Rede.Trechos);
            var problemas = topologia.Pendencias.ToList();
            var notas = new List<string>();
            var tubos = new Pipe[topologia.Segmentos.Count];
            var familias = new Dictionary<int, (TipoTrechoSanitario Rede, int? Origem)>();
            var visuais = new List<ConexaoVisualDaPrevia>();
            var destinos = new List<string>();
            var impedimentos = new List<string>();
            var vigas = new VigasDaPrevia();
            MontagemVisualDaPrevia Resultado() => new MontagemVisualDaPrevia(topologia.Segmentos.Select((s,i) => new EixoTuboDaPrevia(s,tubos[i])).ToArray(),
                visuais,problemas,notas,destinos,impedimentos,vigas);
            if (topologia.Segmentos.Count == 0) return Resultado();
            if (doc.IsReadOnly || doc.IsModifiable)
            {
                problemas.Add("Conexões sem ensaio. O documento precisa permitir uma transação temporária independente.");
                return Resultado();
            }
            var catalogo = new TiposDeTuboDaPrevia(doc,vista,opcao,escolher);
            if (catalogo.Nivel == null) { problemas.Add("Falta o nível de referência para ensaiar as conexões."); return Resultado(); }

            using (var grupo = new TransactionGroup(doc,"One Click · ensaio de conexões"))
            {
                if (grupo.Start() != TransactionStatus.Started)
                { problemas.Add("O Revit recusou o início do ensaio de conexões."); return Resultado(); }
                try
                {
                    // A ligação ao destino explícito só ocorre depois de montar os ramais, dentro deste grupo reversível.
                    var perfis = topologia.Segmentos.Select(s => catalogo.Escolher(s.Trecho)).ToArray();
                    var indices = new List<int>();
                    for (int i = 0; i < tubos.Length; i++)
                    {
                        var trecho = topologia.Segmentos[i].Trecho;
                        if (perfis[i].HasValue) indices.Add(i);
                        else
                            problemas.Add($"{trecho.Tipo} DN {trecho.DnMm:0}: falta no projeto um tipo de tubo com segmento e diâmetro aplicáveis.");
                    }
                    string CriarTubos(IReadOnlyList<int> lote) => Transacao(doc,"Criar tubos temporários",() =>
                    {
                        foreach (int i in lote)
                        {
                            var trecho = topologia.Segmentos[i].Trecho;
                            var perfil = perfis[i].Value;
                            tubos[i] = Pipe.Create(doc,perfil.Sistema,perfil.Tipo,catalogo.Nivel.Id,trecho.InicioMm.EmPes(),trecho.FimMm.EmPes());
                            var diametro = tubos[i].get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM);
                            if (!diametro.Set(trecho.DnMm/304.8)) throw new InvalidOperationException("Diâmetro recusado pelo tipo do tubo.");
                        }
                        doc.Regenerate();
                        foreach (int i in lote)
                            if (Math.Abs(tubos[i].Diameter*304.8-topologia.Segmentos[i].Trecho.DnMm) > 0.5)
                                throw new InvalidOperationException("Diâmetro diferente do planejado.");
                    });
                    // Os tubos ainda são independentes. Se o Revit rejeitar o lote, isole o trecho recusado.
                    if (indices.Count > 0 && CriarTubos(indices) != null)
                        foreach (int i in indices)
                        {
                            string falha = CriarTubos(new[]{i});
                            if (falha == null) continue;
                            tubos[i] = null;
                            var trecho = topologia.Segmentos[i].Trecho;
                            problemas.Add($"{trecho.Tipo} DN {trecho.DnMm:0}: {falha}");
                        }
                    Pipe[] Adjacentes(NoConexaoSanitaria no) => no.Portas.Select(p => tubos[p.IndiceSegmento]).ToArray();
                    void Registrar(NoConexaoSanitaria no,List<int> ids)
                    {
                        var rede = topologia.Segmentos[no.Portas[0].IndiceSegmento].Trecho.Tipo;
                        var origens = no.Portas.Select(p => topologia.Segmentos[p.IndiceSegmento].Trecho.PecaId).Distinct().ToArray();
                        foreach (int id in ids) familias[id] = (rede, origens.Length == 1 ? origens[0] : null);
                    }
                    int fimDoLote = 0;
                    for (int iNo=0; iNo<topologia.Nos.Count; iNo++)
                    {
                        var no = topologia.Nos[iNo];
                        // Joelho e transição só admitem uma tentativa. Ensaiar os consecutivos em
                        // ordem; se qualquer encaixe falhar, reproduzir o diagnóstico nó a nó.
                        if (iNo >= fimDoLote && no.Portas.Count == 2)
                        {
                            fimDoLote = iNo;
                            while (fimDoLote < topologia.Nos.Count && topologia.Nos[fimDoLote].Portas.Count == 2 &&
                                topologia.Nos[fimDoLote].Portas.All(p => tubos[p.IndiceSegmento] != null)) fimDoLote++;
                            if (fimDoLote - iNo >= 2)
                            {
                                var conexoes = new List<List<int>>();
                                string falha = Transacao(doc,"Ensaiar conexões de roteamento",() =>
                                {
                                    for (int k=iNo; k<fimDoLote; k++)
                                    {
                                        var atual = topologia.Nos[k];
                                        conexoes.Add(MontarConexao(doc,topologia,atual,Adjacentes(atual),null));
                                    }
                                });
                                if (falha == null)
                                {
                                    for (int k=iNo; k<fimDoLote; k++) Registrar(topologia.Nos[k],conexoes[k-iNo]);
                                    iNo = fimDoLote - 1;
                                    continue;
                                }
                            }
                        }
                        var adjacentes = Adjacentes(no);
                        string local = $"{no.Tipo} DN {string.Join("/", no.Portas.Select(p => p.DnMm.ToString("0")))} a {no.AnguloGraus:0.#}°";
                        if (adjacentes.Any(t => t == null)) { problemas.Add(local + " sem ensaio por falta de tubo compatível."); continue; }
                        List<int> ids = null;
                        string ultimaFalha = null;
                        string falhaExemplar = null;
                        var tentativas = no.Portas.Count==3 ? JuncaoTemporaria.Tentativas(doc,no,adjacentes) : new[] { new TentativaJuncao() };
                        foreach (var tentativa in tentativas)
                        {
                            List<int> criadas=null;
                            ultimaFalha = Transacao(doc,"Ensaiar conexão de roteamento",
                                () => criadas = MontarConexao(doc,topologia,no,adjacentes,tentativa));
                            if (tentativa.UsarExemplar) falhaExemplar=ultimaFalha;
                            if (ultimaFalha == null) { ids=criadas; break; }
                        }
                        if (ids == null)
                        {
                            problemas.Add(local + " sem encaixe nas preferências e folgas do projeto. " + ultimaFalha +
                                (falhaExemplar != null && falhaExemplar!=ultimaFalha ? " Ensaio com exemplar: " + falhaExemplar : ""));
                            continue;
                        }
                        Registrar(no,ids);
                    }
                    foreach (var d in opcao.Rede.DestinosAtendidos)
                    {
                        string local = DerivacaoNaPrumada.Consultar(d,out _) ? $"{d.Rede} · nova derivação na prumada {d.ElementoId}, Z {d.PontoMm.Z:0} mm" :
                            $"{d.Rede} · destino {d.ElementoId}, boca {d.ConectorId}";
                        var ponto = d.PontoMm.EmPes();
                        var finais = Enumerable.Range(0,tubos.Length).Where(i => topologia.Segmentos[i].Trecho.Tipo == d.Rede &&
                            topologia.Segmentos[i].Trecho.FimMm.EmPes().DistanceTo(ponto) < 0.5/304.8).ToArray();
                        if (finais.Length != 1 || tubos[finais[0]] == null)
                        { impedimentos.Add(local + ": falta o tubo para ensaiar a chegada."); continue; }
                        int fim = finais[0];
                        FamilyInstance luva = null;
                        double aparoMm = 0;
                        string erro = Transacao(doc,"Ensaiar chegada ao destino",() =>
                        {
                            luva = DestinosDeDescarga.Ligar(doc,tubos[fim],d,out aparoMm);
                            ConferirDeclividade(tubos[fim],topologia.Segmentos[fim]);
                        });
                        if (erro != null)
                        {
                            var grupoDestino = doc.GetElement(new ElementId(d.ElementoId))?.GroupId;
                            if (grupoDestino != null && grupoDestino != ElementId.InvalidElementId &&
                                (erro.IndexOf("grupo",StringComparison.OrdinalIgnoreCase) >= 0 ||
                                 erro.IndexOf("group",StringComparison.OrdinalIgnoreCase) >= 0))
                                erro = $"O Revit impediu a ligação no grupo {grupoDestino.IntegerValue}. {erro}";
                            impedimentos.Add(local + ": " + erro);
                        }
                        else
                        {
                            if (luva != null) familias[luva.Id.IntegerValue] = (d.Rede,topologia.Segmentos[fim].Trecho.PecaId);
                            destinos.Add(aparoMm > 0 ? $"{local} · aparo no tubo receptor para a luva: {aparoMm:0.#} mm" : local);
                        }
                    }
                    var elementos = tubos.Where(t => t != null).Cast<Element>().Concat(familias.Keys.Select(i => doc.GetElement(new ElementId(i))));
                    vigas.Conferir(doc,elementos,opcao.Pecas.Select(p => p.Id),vista,problemas.Count == 0 && impedimentos.Count == 0);
                    if (familias.Count > 0)
                    {
                        var geometrias = GeometriaVisualFamilia.Capturar(doc,vista,familias.Keys);
                        foreach (var item in familias)
                        {
                            var f = (FamilyInstance)doc.GetElement(new ElementId(item.Key));
                            if (!geometrias.TryGetValue(item.Key,out var g)) g = GeometriaVisualFamilia.CorpoFisicoDaConexao(f);
                            if (g != null) visuais.Add(new ConexaoVisualDaPrevia(f,item.Value.Rede,item.Value.Origem,g,catalogo.Nivel.Id));
                            else problemas.Add($"{f.Symbol.FamilyName} · {f.Symbol.Name} sem representação disponível nesta vista ou no corpo físico.");
                        }
                    }
                    problemas.AddRange(catalogo.Pendencias);
                    notas.AddRange(catalogo.Notas);
                    return Resultado();
                }
                finally
                {
                    if (grupo.RollBack() != TransactionStatus.RolledBack)
                        throw new InvalidOperationException("O Revit não confirmou a reversão do ensaio de conexões.");
                }
            }
        }

        private static List<int> MontarConexao(Document doc,TopologiaConexoesSanitarias topologia,NoConexaoSanitaria no,
            Pipe[] adjacentes,TentativaJuncao tentativa)
        {
            var ponto = no.PontoMm.EmPes();
            var portas = adjacentes.Select(t => Ponta(t,ponto)).ToArray();
            if (portas.Any(c => c.IsConnected)) throw new InvalidOperationException("O comprimento livre não comporta outra bolsa.");
            FamilyInstance conexao;
            switch (no.Tipo)
            {
                case TipoConexaoSanitaria.Joelho: conexao = doc.Create.NewElbowFitting(portas[0],portas[1]); break;
                case TipoConexaoSanitaria.Transicao: conexao = doc.Create.NewTransitionFitting(portas[0],portas[1]); break;
                default: conexao = JuncaoTemporaria.Criar(doc,adjacentes,no,tentativa); break;
            }
            doc.Regenerate();
            var ids = ConferirLigacoes(conexao,adjacentes);
            for (int i=0; i<adjacentes.Length; i++)
                ConferirDeclividade(adjacentes[i],topologia.Segmentos[no.Portas[i].IndiceSegmento]);
            if (no.Tipo == TipoConexaoSanitaria.Joelho)
            {
                var bocas = PortasFisicas(conexao).ToArray();
                double graus = 180-bocas[0].CoordinateSystem.BasisZ.AngleTo(bocas[1].CoordinateSystem.BasisZ)*180/Math.PI;
                if (Math.Abs(graus-no.AnguloGraus)>1)
                    throw new InvalidOperationException($"O ângulo montado, {graus:0.#}°, divergiu do eixo proposto.");
            }
            return ids;
        }

        internal static IEnumerable<Connector> PortasFisicas(FamilyInstance f) =>
            f.MEPModel.ConnectorManager.Connectors.Cast<Connector>().Where(c => c.ConnectorType == ConnectorType.End && c.Domain == Domain.DomainPiping);

        internal static Connector Ponta(Pipe tubo,XYZ ponto) => tubo.ConnectorManager.Connectors.Cast<Connector>()
            .Where(c => c.ConnectorType == ConnectorType.End).OrderBy(c => c.Origin.DistanceTo(ponto)).First();

        private static void ConferirDeclividade(Pipe tubo, SegmentoConexaoSanitaria segmento)
        {
            var eixo = new EixoTuboDaPrevia(segmento, tubo);
            var delta = (eixo.Fim - eixo.Inicio) * 304.8;
            var t = segmento.Trecho;
            double distancia = Math.Sqrt(delta.X * delta.X + delta.Y * delta.Y);
            bool ventilacao = t.Tipo == TipoTrechoSanitario.Ventilacao;
            double desnivel = ventilacao ? delta.Z : -delta.Z;
            double minimo = ventilacao ? 1 : DeclividadeRamal.MinimoUsual(t.DnMm);
            // As bolsas aparadas podem diferir dos eixos analíticos em frações de micrômetro.
            const double toleranciaCotaMm = 0.001;
            if (desnivel <= 0 || desnivel + toleranciaCotaMm < distancia * minimo / 100)
                throw new InvalidOperationException($"O encaixe altera a inclinação do trecho {t.Tipo} DN {t.DnMm:0} abaixo de {minimo:0.#}% no sentido previsto.");
        }

        // Um tê redutor pode incluir transições distintas, criadas pelo próprio Revit.
        private static List<int> ConferirLigacoes(FamilyInstance primeira, Pipe[] esperados)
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
                    if (refs.Length != 1 || porta.Origin.DistanceTo(refs[0].Origin)*304.8 > 0.5 ||
                        Math.Abs(MontadorRamal.DnMm(porta)-MontadorRamal.DnMm(refs[0])) > 0.5)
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
                    return e.Message;
                }
            }
        }

        private sealed class Falhas : IFailuresPreprocessor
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
