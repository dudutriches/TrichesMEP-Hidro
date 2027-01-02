using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.TextoTracadoRamal;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    internal sealed class ResultadoMontagemRamal
    {
        internal ResultadoMontagemRamal(ElementId tuboFinalId, int conectorFinalId, ElementId[] conexoesIds, bool conectado, ElementId[] tubosIds)
        {
            TuboFinalId = tuboFinalId;
            ConectorFinalId = conectorFinalId;
            ConexoesIds = conexoesIds;
            TubosIds = tubosIds;
            Conectado = conectado;
        }

        internal ElementId TuboFinalId { get; }
        internal int ConectorFinalId { get; }
        /// <summary>Apenas peças criadas, sem a origem ou o alvo existente e sem IDs de encaixes diretos.</summary>
        internal ElementId[] ConexoesIds { get; }
        /// <summary>Tubos da geometria calculada, na ordem de montante para jusante.</summary>
        internal ElementId[] TubosIds { get; }
        /// <summary>A ponta final foi ligada à ponta de destino e conferida: não há ponta livre para continuar.</summary>
        internal bool Conectado { get; }
    }

    /// <summary>A ponta escolhida não serve de origem do ramal, e o usuário pode escolher outra.</summary>
    internal sealed class OrigemRecusada : InvalidOperationException
    {
        internal OrigemRecusada(string mensagem) : base(mensagem) { }
    }

    /// <summary>Tudo o que o traçado lê e escreve nos tubos do modelo: que tubo e que ponta servem, a montagem da
    /// rota e a conferência do que o Revit criou.</summary>
    internal static partial class MontadorRamal
    {
        private const double ToleranciaPes = TracadoRamal.ToleranciaDeLigacaoMm / Medida.MmPorPe;
        // Meio centésimo de grau: o Revit ainda mostra a peça com 45,00°. A luva com comprimento leva a ponta do tubo
        // ligado a ela para o próprio conector, e isso gira o tubo, e a curva vizinha, em milésimos de grau.
        private const double ToleranciaDeAngulo = 0.005 * Math.PI / 180;
        private const string OrigemMudou = "A origem mudou. Selecione a ponta novamente.";
        private const string NaoIniciou = "Não foi possível iniciar a montagem.";

        private const string TuboInvalido = "Selecione um tubo reto de esgoto sanitário, águas pluviais ou ventilação, " +
            "com nível de referência, direção definida em planta e sem fixação.";

        internal static Connector PontaPreSelecionada(Pipe tubo)
        {
            if (!TuboDeOrigem(tubo)) return null;
            Connector[] pontas = LeituraDeTubo.Pontas(tubo);
            if (pontas.Length != 2) return null;
            int? indice = IndiceDaPontaUnica(PontaDeSaida(pontas[0]), PontaDeSaida(pontas[1]));
            return indice.HasValue ? pontas[indice.Value] : null;
        }

        private static int? IndiceDaPontaUnica(bool primeira, bool segunda) =>
            primeira == segunda ? (int?)null : primeira ? 0 : 1;

        internal static Connector EscolherOrigem(Pipe tubo, XYZ clique)
        {
            if (!TuboDeOrigem(tubo)) throw new OrigemRecusada(TuboInvalido);
            Connector[] pontas = LeituraDeTubo.Pontas(tubo);
            if (pontas.Length != 2 || !clique.Finito())
                throw new OrigemRecusada("Clique perto de uma das duas extremidades do tubo.");

            // O ponto selecionado em planta pode estar na cota do plano de trabalho, acima do tubo.
            double Distancia(Connector c) => DistanciaXY(c.Origin, clique);
            pontas = pontas.OrderBy(Distancia).ToArray();
            if (Math.Abs(Distancia(pontas[1]) - Distancia(pontas[0])) <= ToleranciaPes)
                throw new OrigemRecusada("Clique mais perto da ponta desejada para definir a saída.");
            if (!PontaDeSaida(pontas[0]))
                throw new OrigemRecusada("Escolha uma ponta livre, circular e com direção definida em planta. Para uma derivação, clique no corpo do tubo a pelo menos dois diâmetros da extremidade.");
            return pontas[0];
        }

        // As duas conferências valem na escolha da origem e de novo na montagem, que pode vir depois de o modelo mudar.
        private static bool TuboDeOrigem(Pipe tubo)
        {
            if (tubo == null || !Ligavel(tubo) || tubo.ReferenceLevel == null) return false;
            var sistema = LeituraDeTubo.Sistema(tubo);
            return SistemaDoTuboSuportado(sistema?.SystemClassification, sistema?.Name);
        }

        private static bool SistemaDoTuboSuportado(MEPSystemClassification? classe, string nome)
        {
            if (classe != MEPSystemClassification.OtherPipe) return SistemaSuportado(classe);
            // O prefixo de catálogo "Pluv" também é usado no dreno de ar-condicionado.
            if (string.IsNullOrWhiteSpace(nome)) return false;
            string rede = nome.Substring(nome.LastIndexOf('-') + 1);
            return ColetorPecasSanitarias.TextoComparavel(rede).Trim() is "pluvial" or "aguas pluviais";
        }

        private static bool SistemaSuportado(MEPSystemClassification? classe) =>
            classe is MEPSystemClassification.Sanitary or MEPSystemClassification.Storm or MEPSystemClassification.Vent;

        private static bool PontaDeSaida(Connector ponta)
        {
            XYZ eixo = ponta.CoordinateSystem.BasisZ;
            return Livre(ponta) && ponta.Shape == ConnectorProfileType.Round &&
                Math.Sqrt(eixo.X * eixo.X + eixo.Y * eixo.Y) >= TracadoRamal.HorizontalMinimo;
        }

        /// <summary>A saída do ramal pela ponta dada: conferida como na escolha da origem, alinhada com a declividade
        /// pedida, e o que o ramal herda dela.</summary>
        internal static SaidaRamal Saida(Pipe tubo, int conectorId, double declividadePercentual) =>
            SaidaOrientada(tubo, conectorId, declividadePercentual, false);

        internal static SaidaRamal SaidaContraEscoamento(Pipe tubo, int conectorId, double declividadePercentual) =>
            SaidaOrientada(tubo, conectorId, declividadePercentual, true);

        private static SaidaRamal SaidaOrientada(Pipe tubo, int conectorId, double declividadePercentual, bool contraEscoamento)
        {
            Connector ponta = tubo?.ConnectorManager.Lookup(conectorId);
            if (ponta == null) throw new OrigemRecusada("A ponta de origem não está disponível.");
            if (EscolherOrigem(tubo, ponta.Origin).Id != conectorId)
                throw new OrigemRecusada("A ponta de continuação ficou ambígua.");
            XYZ eixo = ponta.CoordinateSystem.BasisZ;
            if (!TracadoRamal.SaidaAlinhada(eixo.X, eixo.Y, contraEscoamento ? -eixo.Z : eixo.Z, declividadePercentual, out double queda))
                throw new OrigemRecusada(TextoTracadoRamal.SaidaDesalinhada(queda, declividadePercentual));
            double dnMm = Unidades.DnMm(ponta);
            return new SaidaRamal(ponta.Origin.EmMm(), eixo.X, eixo.Y, SistemaId(tubo), dnMm, declividadePercentual,
                TracadoRamal.ComprimentoMinimoMm(dnMm, tubo.Document.Application.ShortCurveTolerance * Medida.MmPorPe));
        }

        internal static PontaLivreRamal PontaLivre(Pipe tubo, Connector ponta) => new PontaLivreRamal(tubo.Id.IntegerValue,
            ponta.Id, ponta.Origin.EmMm(), ponta.CoordinateSystem.BasisZ.SemUnidade(), Unidades.DnMm(ponta), SistemaId(tubo));

        /// <summary>Pontas e bocas livres visíveis na vista, fora o elemento de origem: as
        /// candidatas a receber o ramal. O modelo não muda durante a prévia, então basta ler uma vez por origem.</summary>
        internal static PontaLivreRamal[] PontasLivres(Document doc, ElementId vistaId, ElementId origemId) =>
            new FilteredElementCollector(doc, vistaId).OfClass(typeof(Pipe)).Cast<Pipe>()
                .Where(t => t.Id != origemId && Ligavel(t) && !PrumadaDeDescarga.Vertical(t))
                .SelectMany(t => LeituraDeTubo.Pontas(t).Where(c => Livre(c) && c.Shape == ConnectorProfileType.Round)
                    .Select(c => PontaLivre(t, c))).Concat(BocasLivres(doc, vistaId, origemId))
                .ToArray();

        /// <summary>Com <paramref name="alvo"/>, a ponta final é ligada à boca capturada. A ligação só é
        /// declarada depois de conferir os conectores reais; qualquer divergência reverte a montagem inteira.</summary>
        internal static ResultadoMontagemRamal Montar(Document doc, ElementId tuboId, int conectorId, RotaRamal rota,
            PontaLivreRamal alvo) => MontarComDerivacao(doc, tuboId, conectorId, rota, alvo, null, null);

        internal static ResultadoMontagemRamal MontarComDerivacao(Document doc, ElementId tuboId, int conectorId,
            RotaRamal rota, PontaLivreRamal alvo, DerivacaoRamal derivacaoOrigem, DerivacaoRamal derivacaoDestino, PerfilRamal perfil = null) =>
            MontarOrientado(doc, tuboId, conectorId, rota, alvo, derivacaoOrigem, derivacaoDestino, false, perfil);

        internal static ResultadoMontagemRamal MontarContraEscoamento(Document doc, ElementId tuboInicialDoDesenho,
            int conectorInicialDoDesenho, RotaRamal rotaFisica, PontaLivreRamal pontaApontada,
            DerivacaoRamal corpoInicialDoDesenho, DerivacaoRamal corpoApontado, PerfilRamal perfil = null) =>
            MontarOrientado(doc, tuboInicialDoDesenho, conectorInicialDoDesenho, rotaFisica, pontaApontada,
                corpoInicialDoDesenho, corpoApontado, true, perfil);

        private static ResultadoMontagemRamal MontarOrientado(Document doc, ElementId tuboId, int conectorId,
            RotaRamal rota, PontaLivreRamal alvo, DerivacaoRamal derivacaoOrigem, DerivacaoRamal derivacaoDestino, bool contraEscoamento, PerfilRamal perfil)
        {
            perfil ??= PerfilRamal.Ler(doc?.GetElement(tuboId), conectorId);
            return PreservarRedeDoTracado(doc, tuboId, alvo?.TuboId ?? derivacaoDestino?.TuboId, liberarDestino =>
                MontarTrechos(doc, tuboId, conectorId, rota, alvo, derivacaoOrigem, derivacaoDestino, contraEscoamento, liberarDestino, perfil), conectorId, perfil.Tipo);
        }

        internal static ResultadoMontagemRamal MontarNaPrumada(Document doc, ElementId tuboId, int conectorId,
            RotaRamal rota, DerivacaoRamal origem, PerfilRamal perfil, PlanoChegadaPrumadaRamal plano)
        {
            if (plano.TuboId == tuboId.IntegerValue)
                throw new InvalidOperationException("O ramal precisa descarregar em outro tubo.");

            ResultadoMontagemRamal Tentar(bool manterHospedeiro) =>
                PreservarRedeDoTracado(doc, tuboId, plano.TuboId, liberarDestino =>
                {
                    var prumada = new ChegadaNaPrumadaRamal(doc, plano, perfil, rota, liberarDestino != null, manterHospedeiro);
                    return MontarTrechos(doc, tuboId, conectorId, rota, null, origem, null, false, liberarDestino, perfil, prumada);
                }, conectorId, perfil.Tipo);

            // A segunda tentativa relê as ligações após a reversão integral da primeira.
            try { return Tentar(false); }
            catch (TomadaPerdidaNoCorte) { return Tentar(true); }
        }

        private static ResultadoMontagemRamal MontarTrechos(Document doc, ElementId tuboId, int conectorId,
            RotaRamal rota, PontaLivreRamal alvo, DerivacaoRamal derivacaoOrigem, DerivacaoRamal derivacaoDestino,
            bool contraEscoamento, Action liberarDestino, PerfilRamal perfil, ChegadaNaPrumadaRamal prumada = null)
        {
            XYZ[] pontos = ValidarRota(doc, rota);
            // A rota é hidráulica. A montagem parte do elemento clicado e segue até o cursor.
            if (contraEscoamento) Array.Reverse(pontos);
            var elemento = doc.GetElement(tuboId) ?? throw new OrigemRecusada(OrigemMudou);
            var origem = new OrigemDaMontagem(elemento, conectorId, perfil, derivacaoOrigem, pontos, rota, contraEscoamento);
            PrincipalDividida saida = origem.Lateral, chegada = null;
            if (derivacaoDestino != null)
            {
                if (alvo != null || derivacaoDestino.TuboId == tuboId.IntegerValue || derivacaoDestino.SistemaId != perfil.Sistema.IntegerValue)
                    throw new InvalidOperationException("A principal de destino precisa ser outro tubo do mesmo sistema.");
                chegada = new PrincipalDividida(doc, derivacaoDestino, pontos.Last(), pontos[pontos.Length - 2], rota,
                    contraEscoamento, confirmarSistemaAposUniao: liberarDestino != null);
            }
            var uniao = alvo == null ? null : new UniaoDePontaRamal(elemento, perfil.Sistema, alvo, pontos.Last(), rota.DiametroMm, contraEscoamento);
            bool conectado = uniao != null || chegada != null || prumada != null;
            return MontarComConferencia(doc, "Traçar Ramal", "Traçar Ramal", liberarDestino, CriarTrechos, ConferirAposCommit,
                "O Revit reverteu a montagem.", "O Revit não confirmou a montagem do ramal.");

            IdsDaMontagem CriarTrechos()
            {
                var (tubos, conexoes) = CriarTubosECurvas(doc, pontos, perfil, rota.DiametroMm, contraEscoamento);
                conexoes[0] = origem.Ligar(tubos[0], pontos[0]);
                doc.Regenerate();
                uniao?.Ligar(tubos.Last());
                chegada?.Ligar(tubos.Last());
                prumada?.Ligar(tubos.Last());
                Connector fim = Conferir(origem, tubos, conexoes, pontos, rota, uniao);
                chegada?.Conferir(fim);
                prumada?.Conferir(fim);
                if (!conectado && (fim.IsConnected || !Perto(fim.Origin, pontos.Last())))
                    throw new InvalidOperationException("A ponta final não ficou livre no destino mostrado.");
                return new IdsDaMontagem(tubos.Select(t => t.Id).ToArray(), conexoes.Select(c => c?.Id).ToArray(), fim.Id);
            }

            ResultadoMontagemRamal ConferirAposCommit(IdsDaMontagem ids)
            {
                var tubosIds = ids.Tubos;
                var conexoesIds = ids.Conexoes;
                Pipe tuboFinal = doc.GetElement(tubosIds.Last()) as Pipe;
                Connector pontaFinal = ConferirPontaFinal(tuboFinal, ids.PortaFinal, rota, pontos.Last(), !conectado);
                // Depois do commit, tudo reobtido por IDs: a ligação só vale se os conectores reais a confirmarem.
                if (origem.ExigeConferencia || conectado)
                {
                    Connector fim = Conferir(origem,
                        tubosIds.Select(id => (Pipe)doc.GetElement(id)).ToArray(),
                        conexoesIds.Select(id => id == null ? null : (FamilyInstance)doc.GetElement(id)).ToArray(), pontos, rota, uniao);
                    if (fim.Id != pontaFinal.Id) throw new InvalidOperationException("A ponta final mudou após a montagem.");
                    chegada?.Conferir(pontaFinal);
                    prumada?.Conferir(pontaFinal);
                    if (saida != null) conexoesIds = conexoesIds.Concat(saida.Pecas).Distinct().ToArray();
                    if (chegada != null) conexoesIds = conexoesIds.Concat(chegada.Pecas).Distinct().ToArray();
                }
                if (prumada != null) conexoesIds = conexoesIds.Concat(prumada.Pecas).ToArray();
                conexoesIds = ConexoesCriadas(conexoesIds, uniao?.Id);
                if (contraEscoamento) Array.Reverse(tubosIds);
                if (prumada?.DiagonalId != null)
                    return new ResultadoMontagemRamal(prumada.DiagonalId, prumada.PortaFinal, conexoesIds, true,
                        tubosIds.Append(prumada.DiagonalId).ToArray());
                return new ResultadoMontagemRamal(tuboFinal.Id, pontaFinal.Id, conexoesIds, conectado, tubosIds);
            }
        }

        private static (Pipe[], FamilyInstance[]) CriarTubosECurvas(Document doc, XYZ[] pontos,
            PerfilRamal perfil, double diametroMm, bool contraEscoamento)
        {
            var tubos = new Pipe[pontos.Length - 1];
            var conexoes = new FamilyInstance[tubos.Length];
            for (int i = 0; i < tubos.Length; i++)
            {
                XYZ alto = contraEscoamento ? pontos[i + 1] : pontos[i];
                XYZ baixo = contraEscoamento ? pontos[i] : pontos[i + 1];
                tubos[i] = perfil.Criar(doc, alto, baixo, diametroMm);
            }
            doc.Regenerate();
            // Cada cotovelo recua as pontas junto ao vértice. A origem é ligada depois.
            for (int i = 1; i < tubos.Length; i++)
            {
                conexoes[i] = doc.Create.NewElbowFitting(Ponta(tubos[i - 1], pontos[i]), Ponta(tubos[i], pontos[i]));
                doc.Regenerate();
            }
            return (tubos, conexoes);
        }

        private static Connector ConferirPontaFinal(Pipe tubo, int porta, RotaRamal rota, XYZ fim, bool livre)
        {
            Connector ponta = tubo?.ConnectorManager.Lookup(porta);
            if (ponta == null || ponta.Domain != Domain.DomainPiping || ponta.ConnectorType != ConnectorType.End ||
                !MesmoDn(ponta, rota) || livre && (ponta.IsConnected || !Perto(ponta.Origin, fim)))
                throw new InvalidOperationException("A ponta final mudou após a montagem. O ramal foi revertido.");
            return ponta;
        }

        // Durante a conferência, o índice de cada curva coincide com o vértice. Só compactar ao entregar o resultado.
        private static ElementId[] ConexoesCriadas(ElementId[] conexoes, ElementId uniao) =>
            conexoes.Append(uniao).Where(id => id != null).ToArray();

        // Uma transação do Revit pode invalidar as referências a tubos e conectores. Só os IDs atravessam o commit.
        private sealed class IdsDaMontagem
        {
            internal readonly ElementId[] Tubos, Conexoes;
            internal readonly int PortaFinal;

            internal IdsDaMontagem(ElementId[] tubos, ElementId[] conexoes, int portaFinal)
            {
                Tubos = tubos;
                Conexoes = conexoes;
                PortaFinal = portaFinal;
            }
        }

        // O grupo permite desfazer tudo se a ponta real não sobreviver ao commit.
        private static ResultadoMontagemRamal MontarComConferencia(Document doc, string nomeGrupo, string nomeTransacao,
            Action liberarDestino, Func<IdsDaMontagem> montar, Func<IdsDaMontagem, ResultadoMontagemRamal> conferir,
            string falhaMontagem, string falhaConfirmacao)
        {
            IdsDaMontagem ids = null;
            ResultadoMontagemRamal resultado = null;
            AlterarComConferencia(doc, nomeGrupo, nomeTransacao, liberarDestino, () => ids = montar(),
                () => resultado = conferir(ids), falhaMontagem, falhaConfirmacao);
            return resultado;
        }

        private static void AlterarComConferencia(Document doc, string nomeGrupo, string nomeTransacao,
            Action liberarDestino, Action alterar, Action conferir, string falhaMontagem, string falhaConfirmacao)
        {
            using (var grupo = new TransactionGroup(doc, nomeGrupo))
            {
                if (grupo.Start() != TransactionStatus.Started) throw new InvalidOperationException(NaoIniciou);
                try
                {
                    liberarDestino?.Invoke();
                    using (var tx = new Transaction(doc, nomeTransacao))
                    {
                        if (tx.Start() != TransactionStatus.Started) throw new InvalidOperationException(NaoIniciou);
                        var falhas = new ErrosMontagem();
                        falhas.Configurar(tx);
                        try
                        {
                            alterar();
                            if (tx.Commit() != TransactionStatus.Committed)
                                throw new InvalidOperationException(falhas.Mensagem ?? falhaMontagem);
                        }
                        catch
                        {
                            if (tx.GetStatus() == TransactionStatus.Started) tx.RollBack();
                            throw;
                        }
                    }
                    conferir();
                    if (grupo.Assimilate() != TransactionStatus.Committed)
                        throw new InvalidOperationException(falhaConfirmacao);
                }
                catch
                {
                    if (grupo.GetStatus() == TransactionStatus.Started) grupo.RollBack();
                    throw;
                }
            }
        }

        /// <summary>Monta de verdade, deixa <paramref name="ler"/> examinar as peças criadas e reverte tudo.
        /// Serve para a prévia conhecer a conexão real do tipo de tubo sem alterar o modelo.</summary>
        internal static void Ensaiar(Document doc, ElementId tuboId, int conectorId, RotaRamal rota,
            Action<ResultadoMontagemRamal> ler)
        {
            using (var ensaio = new TransactionGroup(doc, "Prévia do ramal"))
            {
                if (ensaio.Start() != TransactionStatus.Started)
                    throw new InvalidOperationException("Não foi possível ensaiar a montagem.");
                try { ler(Montar(doc, tuboId, conectorId, rota, null)); }
                finally { if (ensaio.GetStatus() == TransactionStatus.Started) ensaio.RollBack(); }
            }
        }

        /// <summary>Família e tipo de cada conexão criada: a prova de que a peça é a do tipo de tubo.</summary>
        internal static string Pecas(Document doc, IEnumerable<ElementId> ids) => string.Join(", ", ids
            .Select(id => (doc.GetElement(id) as FamilyInstance)?.Symbol).Where(s => s != null)
            .Select(s => s.FamilyName + " : " + s.Name).Distinct());

        // Devolve os pontos da rota em pés, depois de conferir que cada trecho tem extensão e desce na declividade dela.
        private static XYZ[] ValidarRota(Document doc, RotaRamal rota)
        {
            if (doc == null || !doc.IsValidObject || doc.IsFamilyDocument || doc.IsReadOnly || rota == null ||
                rota.PontosMm == null || rota.PontosMm.Count < 2 || rota.PontosMm.Any(p => !Medida.Finito(p)) ||
                !Medida.Positivo(rota.DiametroMm) || !Medida.Positivo(rota.DeclividadePercentual))
                throw new ArgumentException("Informe um traçado válido, com DN e declividade positivos.");
            XYZ[] pontos = rota.EmPes();
            for (int i = 1; i < pontos.Length; i++)
            {
                XYZ delta = pontos[i] - pontos[i - 1];
                double horizontal = Math.Sqrt(delta.X * delta.X + delta.Y * delta.Y);
                if (!delta.Finito() || !Medida.Positivo(horizontal) || horizontal <= doc.Application.ShortCurveTolerance ||
                    delta.Z >= 0 || Math.Abs(delta.Z + horizontal * rota.DeclividadePercentual / 100) > ToleranciaPes)
                    throw new ArgumentException("Cada trecho precisa ter extensão e manter a declividade calculada.");
            }
            return pontos;
        }

        private static XYZ ConferirExistente(Pipe tubo, int idPonta, XYZ outraPonta, XYZ pontaAntes, double dnMm,
            string papel, double? recuoMaximoMm = null, double excentricidadePes = 0)
        {
            Connector ponta = tubo.ConnectorManager.Lookup(idPonta);
            Connector[] depois = LeituraDeTubo.Pontas(tubo);
            if (ponta == null || depois.Length != 2 || depois.Any(c => !TemDn(c, dnMm)))
                throw new InvalidOperationException("A conexão alterou a ponta ou o DN do tubo de " + papel + ".");
            XYZ eixo = (pontaAntes - outraPonta).Normalize();
            XYZ recuo = pontaAntes - ponta.Origin;
            XYZ oposta = depois.Single(c => c.Id != idPonta).Origin;
            double axial = recuo.DotProduct(eixo);
            double limite = (recuoMaximoMm ?? dnMm) / Medida.MmPorPe;
            if (!Perto(oposta, outraPonta) ||
                DistanciaDoEixo(ponta.Origin, pontaAntes, eixo) > ToleranciaPes + excentricidadePes ||
                axial < -ToleranciaPes || (recuoMaximoMm.HasValue ? axial : recuo.GetLength()) > limite ||
                (ponta.Origin - oposta).DotProduct(eixo) <= tubo.Document.Application.ShortCurveTolerance)
                throw new InvalidOperationException("A conexão deslocou o tubo de " + papel + " além do permitido.");
            return oposta;
        }

        private static bool LigadaEntre(FamilyInstance conexao, Connector a, Connector b, RotaRamal rota) =>
            PortasEntre(conexao, a, b, rota.DiametroMm, rota.DiametroMm) != null;

        private static Connector[] PortasEntre(FamilyInstance conexao, Connector a, Connector b, double dnA, double dnB)
        {
            Connector[] portas = Portas(conexao);
            if (a == null || b == null || portas == null || portas.Length != 2 ||
                portas.Any(p => p.Domain != Domain.DomainPiping || p.Shape != ConnectorProfileType.Round)) return null;
            if (!Ligados(portas[0], a)) Array.Reverse(portas);
            return TemDn(portas[0], dnA) && TemDn(portas[1], dnB) && Ligados(portas[0], a) && Ligados(portas[1], b)
                ? portas : null;
        }

        // Devolve a ponta final do último tubo.
        private static Connector Conferir(OrigemDaMontagem origem, Pipe[] tubos, FamilyInstance[] conexoes,
            XYZ[] pontos, RotaRamal rota, UniaoDePontaRamal uniao)
        {
            Connector anterior = null;
            for (int i = 0; i < tubos.Length; i++)
            {
                Connector[] extremidades = LeituraDeTubo.Pontas(tubos[i]);
                if (!origem.Perfil.Confere(tubos[i]) || extremidades.Length != 2 || extremidades.Any(p => !MesmoDn(p, rota)))
                    throw new InvalidOperationException("O ramal não manteve o tipo, o nível, o sistema ou o DN previsto.");
                Connector inicio = extremidades.OrderBy(c => c.Origin.DistanceTo(pontos[i])).First();
                Connector fim = extremidades.Single(c => c.Id != inicio.Id);
                XYZ eixo = (pontos[i + 1] - pontos[i]).Normalize();
                XYZ delta = fim.Origin - inicio.Origin;
                double excentricidade = i == tubos.Length - 1 && uniao != null ? uniao.ConferirLigacao(inicio, fim, eixo) : 0;
                if (delta.DotProduct(eixo) <= tubos[i].Document.Application.ShortCurveTolerance ||
                    DistanciaDoEixo(inicio.Origin, pontos[i], eixo) > ToleranciaPes ||
                    DistanciaDoEixo(fim.Origin, pontos[i], eixo) > ToleranciaPes + excentricidade)
                    throw new InvalidOperationException("As conexões alteraram a direção ou a declividade mostrada na prévia.");

                if (i == 0) origem.ConferirInicio(inicio, conexoes[0], pontos[0], rota);
                else if (!LigadaEntre(conexoes[i], anterior, inicio, rota))
                    throw new InvalidOperationException("O Revit não ligou fisicamente as duas pontas à conexão.");
                // Curva com ângulo fora do nominal não existe no catálogo: a montagem não a deixa no modelo.
                if (i > 0 && !(Math.Abs(Dobra(conexoes[i]) - Math.PI / 4) <= ToleranciaDeAngulo))
                    throw new InvalidOperationException(
                        $"A curva criada ficou com {Numero(Dobra(conexoes[i]) * 180 / Math.PI, "0.###")}°, e não com 45°: essa peça não existe no catálogo.");
                anterior = fim;
            }
            return anterior;
        }

        private static bool Ligavel(Pipe tubo) => !tubo.Pinned && (tubo.Location as LocationCurve)?.Curve is Line;

        private static bool Livre(Connector c) =>
            c.Domain == Domain.DomainPiping && c.ConnectorType == ConnectorType.End && !c.IsConnected;

        private static bool MesmoDn(Connector c, RotaRamal rota) => TemDn(c, rota.DiametroMm);

        private static bool TemDn(Connector c, double dnMm) => c.Shape == ConnectorProfileType.Round
            && Math.Abs(Unidades.DnMm(c) - dnMm) <= TracadoRamal.ToleranciaDeDnMm;

        private static int SistemaId(Pipe tubo) => LeituraDeTubo.Sistema(tubo)?.Id.IntegerValue ?? -1;

        // Nulo quando a conexão não tem conectores.
        private static Connector[] Portas(FamilyInstance conexao) => conexao?.MEPModel?.ConnectorManager?.Connectors
            .Cast<Connector>().Where(c => c.ConnectorType == ConnectorType.End).ToArray();

        // Ângulo da curva pelos conectores, que apontam para fora da peça: zero numa peça reta.
        private static double Dobra(FamilyInstance conexao)
        {
            Connector[] portas = Portas(conexao);
            return Math.PI - portas[0].CoordinateSystem.BasisZ.AngleTo(portas[1].CoordinateSystem.BasisZ);
        }

        private static bool Perto(XYZ a, XYZ b) => a.DistanceTo(b) <= ToleranciaPes;
        private static double DistanciaDoEixo(XYZ p, XYZ inicio, XYZ direcao) => (p - inicio).CrossProduct(direcao).GetLength();
        // Opostos até 1°, pelos conectores reais. Não é o limite da rota (TracadoRamal.LimiteDeAlinhamentoGraus):
        // a luva com comprimento fica no eixo do tubo existente e leva a ponta do tubo novo ao conector dela, o que
        // aumenta a quebra entre os dois na razão L/(L - c), com L o tubo e c o recuo da luva (pela conta, 0,80° vira
        // 0,92° com 200 e 26 mm). Apertar para o limite da rota reverteria ligações que hoje se montam.
        private static bool Ligados(Connector a, Connector b) =>
            a.IsConnected && b.IsConnected && a.IsConnectedTo(b) && b.IsConnectedTo(a) && Perto(a.Origin, b.Origin) &&
            a.CoordinateSystem.BasisZ.DotProduct(b.CoordinateSystem.BasisZ) <= -Math.Cos(Math.PI / 180);

        private static Connector Ponta(Pipe tubo, XYZ posicao) =>
            LeituraDeTubo.Pontas(tubo).OrderBy(c => c.Origin.DistanceTo(posicao)).First();
    }
}
