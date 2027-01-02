using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    /// <summary>O que um ponto da planta significa para o ramal: a ponta livre capturada perto dele ou o próprio
    /// ponto, as rotas até lá e o que dizer ao usuário.</summary>
    public sealed class DestinoRamal
    {
        private DestinoRamal(Ponto pontoMm, IReadOnlyList<AlternativaRamal> alternativas, CapturaRamal captura,
            string aviso, string semRota)
        {
            PontoMm = pontoMm; Alternativas = alternativas; Captura = captura; Aviso = aviso; SemRota = semRota;
        }

        /// <summary>A ponta capturada, quando há; senão o ponto avaliado.</summary>
        public Ponto PontoMm { get; }
        public IReadOnlyList<AlternativaRamal> Alternativas { get; }
        /// <summary>Nulo sem ponta livre no alcance ou com a captura desligada.</summary>
        public CapturaRamal Captura { get; }
        public CapturaPrincipalRamal Principal { get; private set; }
        public CapturaPrumadaRamal Prumada { get; private set; }
        private CapturaPrincipalRamal _principalParaReaproveitar;
        private TracadoContraEscoamento _contra;
        public ReaproveitamentoRamal Reaproveitamento { get; private set; }
        public DerivacaoRamal CorpoApontado => _contra?.DerivacaoApontada ?? Principal?.Derivacao;
        public PontaLivreRamal PontaApontada => _contra?.PontaApontada ?? Captura?.Ponta;
        public SaidaRamal SaidaLateral { get; private set; }
        public double AnguloNaOrigem { get; private set; }
        /// <summary>O que o usuário precisa ver junto das rotas; nulo quando não há.</summary>
        public string Aviso { get; }
        /// <summary>Por que não há rota; nulo quando há.</summary>
        public string SemRota { get; }

        public string AvisoPara(AlternativaRamal alternativa, int? tuboDaOrigem)
        {
            if (_contra != null) return _contra.AvisoPara(alternativa);
            if (Reaproveitamento != null) return Reaproveitamento.AvisoPara(alternativa);
            string chegada = Principal?.AvisoPara(alternativa) ?? Aviso;
            if (SaidaLateral == null || !tuboDaOrigem.HasValue) return chegada;
            string peca = AnguloNaOrigem == 45 ? "junção de 45°" : "tê de 90°";
            string saida = $"Saída por {peca} no tubo {tuboDaOrigem}.";
            return chegada == null ? saida : saida + "\n" + chegada;
        }

        public static DestinoRamal DoContraEscoamento(TracadoContraEscoamento contra) =>
            new DestinoRamal(contra.PontoMm, contra.Alternativas, null, null, contra.SemRota)
            {
                _contra = contra, SaidaLateral = contra.SaidaNoDesenho, AnguloNaOrigem = contra.AnguloNaPrincipal
            };

        public DestinoRamal ComReaproveitamento(UltimoTrechoRamal ultimo, double declividade, string soRetoPorque)
        {
            var principal = Principal ?? _principalParaReaproveitar;
            if (ultimo == null || principal == null) return this;
            var plano = ReaproveitamentoRamal.Avaliar(ultimo, principal.Derivacao, declividade);
            var rotas = plano.Alternativas.Where(a => soRetoPorque == null || a.EhReta).ToArray();
            if (rotas.Length == 0 && (Captura != null || Alternativas.Count > 0)) return this;
            return new DestinoRamal(principal.Derivacao.PontoMm, rotas, null, null, rotas.Length > 0 ? null : plano.Recusa ?? soRetoPorque)
                { Principal = principal, Reaproveitamento = plano };
        }

        /// <param name="soRetoPorque">Por que só o ramal reto está disponível (o tipo de tubo não montou a curva no
        /// ensaio); nulo quando todas as rotas valem. Com ele, as rotas com curva saem e o motivo acompanha o destino.</param>
        public static DestinoRamal Avaliar(SaidaRamal saida, IReadOnlyCollection<PontaLivreRamal> pontas, Ponto pontoMm,
            double raioMm, bool capturar, string soRetoPorque) =>
            AvaliarComPrincipais(saida, pontas, null, pontoMm, raioMm, capturar, soRetoPorque, null);

        public static DestinoRamal AvaliarComPrincipais(SaidaRamal saida, IReadOnlyCollection<PontaLivreRamal> pontas,
            IReadOnlyCollection<TrechoPrincipalRamal> principais, Ponto pontoMm, double raioMm, bool capturar,
            string soRetoPorque, double? declividadeOrigem, DerivacaoRamal origemLateral = null, double anguloOrigem = 45) =>
            AvaliarNoSentido(saida, pontas, principais, pontoMm, raioMm, capturar, soRetoPorque, declividadeOrigem,
                false, origemLateral, anguloOrigem);

        /// <summary>A espera aproveitável tem preferência. Só mede o catálogo se a coluna disputar a captura.</summary>
        public static DestinoRamal AvaliarComPrumadas(SaidaRamal saida, IReadOnlyCollection<PontaLivreRamal> pontas,
            IReadOnlyCollection<TrechoPrincipalRamal> principais, IReadOnlyCollection<ColunaPrumadaRamal> colunas,
            Ponto cursor, double raioMm, bool capturar, string soRetoPorque, double? declividadeOrigem, bool contraEscoamento,
            DerivacaoRamal origemLateral, UltimoTrechoRamal ultimo, Func<TrechoColunaRamal, int, MedidaEntradaPrumadaRamal> medir)
        {
            var horizontal = AvaliarHorizontal(saida, pontas, principais, cursor, raioMm, capturar, soRetoPorque,
                declividadeOrigem, contraEscoamento, origemLateral, ultimo);
            if (!capturar || colunas == null || colunas.Count == 0 || !Medida.Finito(raioMm)) return horizontal;
            double alcance = horizontal.AlcanceDaPrumada(cursor, raioMm, principais);
            if (alcance < 0) return horizontal;
            var perto = colunas.Select(c => (Coluna: c, Distancia: Medida.Horizontal(c.Eixo, cursor)))
                .Where(c => c.Distancia <= alcance).OrderBy(c => c.Distancia).ToArray();
            DestinoRamal recusada = null;
            foreach (var alvo in perto)
            {
                if (alvo.Distancia > perto[0].Distancia + Medida.Epsilon) break;
                if (horizontal.CorpoApontado != null && horizontal.Alternativas.Count > 0 &&
                    alvo.Distancia + Medida.Epsilon >= Medida.Horizontal(cursor, horizontal.CorpoApontado.PontoMm)) break;
                var destino = NaColuna(saida, alvo.Coluna, origemLateral, contraEscoamento, soRetoPorque, medir);
                if (destino.Alternativas.Count > 0) return destino;
                recusada ??= destino;
            }
            return horizontal.PontaEmPlanta ? horizontal : recusada ?? horizontal;
        }

        private bool PontaEmPlanta => PontaApontada != null &&
            Medida.Horizontal(default, PontaApontada.Direcao) >= TracadoRamal.HorizontalMinimo;

        private double AlcanceDaPrumada(Ponto cursor, double raio, IReadOnlyCollection<TrechoPrincipalRamal> principais)
        {
            if (PontaEmPlanta)
            {
                if (Alternativas.Count > 0 || Captura is { Recusa: null }) return -1;
                var proprio = principais?.FirstOrDefault(t => t.TuboId == PontaApontada.TuboId)?.Projetar(cursor.X, cursor.Y, 0);
                double limite = Medida.Horizontal(cursor, PontaApontada.PosicaoMm);
                if (proprio != null) limite = Math.Min(limite, Medida.Horizontal(cursor, proprio.PontoMm));
                return Math.Min(raio, limite - Medida.Epsilon);
            }
            if (CorpoApontado == null) return raio;
            return Math.Min(raio, Medida.Horizontal(cursor, CorpoApontado.PontoMm) + Medida.Epsilon);
        }

        private static DestinoRamal AvaliarHorizontal(SaidaRamal saida, IReadOnlyCollection<PontaLivreRamal> pontas,
            IReadOnlyCollection<TrechoPrincipalRamal> principais, Ponto cursor, double raio, bool capturar, string soRetoPorque,
            double? declividadeOrigem, bool contra, DerivacaoRamal origem, UltimoTrechoRamal ultimo)
        {
            if (contra)
                return DoContraEscoamento(origem == null
                    ? TracadoContraEscoamento.DaPonta(saida, declividadeOrigem, pontas, principais, cursor, raio, capturar, soRetoPorque)
                    : TracadoContraEscoamento.DaPrincipal(origem, saida.DeclividadePercentual, saida.DiametroMm,
                        saida.ComprimentoMinimoMm, pontas, principais, cursor, raio, capturar, soRetoPorque));
            if (origem != null)
                return AvaliarSaidaLateral(origem, saida.DeclividadePercentual, saida.ComprimentoMinimoMm,
                    pontas, principais, cursor, raio, capturar, soRetoPorque, saida.DiametroMm);
            return AvaliarComPrincipais(saida, pontas, principais, cursor, raio, capturar, soRetoPorque, declividadeOrigem)
                .ComReaproveitamento(ultimo, saida.DeclividadePercentual, soRetoPorque);
        }

        private static DestinoRamal NaColuna(SaidaRamal saida, ColunaPrumadaRamal coluna, DerivacaoRamal origem,
            bool contra, string soRetoPorque, Func<TrechoColunaRamal, int, MedidaEntradaPrumadaRamal> medir)
        {
            DestinoRamal AvaliarSaida(SaidaRamal s, double angulo)
            {
                var alvo = CapturaPrumadaRamal.Avaliar(s, coluna, contra, soRetoPorque, medir);
                var centro = alvo.Alternativas.FirstOrDefault()?.ChegadaPrumada.CentroMm ?? coluna.Eixo;
                return new DestinoRamal(centro, alvo.Alternativas, null, soRetoPorque, alvo.Recusa) { Prumada = alvo };
            }
            // Não há reflexão da coluna. Ela só recebe uma descarga no sentido do escoamento.
            if (origem == null || contra) return AvaliarSaida(saida, 0);
            return EscolherSaidaLateral(origem, saida.DeclividadePercentual, saida.ComprimentoMinimoMm,
                coluna.Eixo, saida.DiametroMm, AvaliarSaida);
        }

        internal static DestinoRamal AvaliarNoSentido(SaidaRamal saida, IReadOnlyCollection<PontaLivreRamal> pontas,
            IReadOnlyCollection<TrechoPrincipalRamal> principais, Ponto pontoMm, double raioMm, bool capturar,
            string soRetoPorque, double? declividadeOrigem, bool contraEscoamento, DerivacaoRamal origemLateral = null, double anguloOrigem = 45)
        {
            CapturaRamal captura = capturar && pontas != null
                ? CapturaRamal.NoCursorNoSentido(saida, pontas, pontoMm.X, pontoMm.Y, raioMm, contraEscoamento) : null;
            double raioPrincipal = captura == null ? raioMm : Math.Min(raioMm, Medida.Horizontal(pontoMm, captura.Ponta.PosicaoMm) - Medida.Epsilon);
            var principal = capturar && (captura == null || captura.Recusa != null) && raioPrincipal >= 0 ? CapturaPrincipalRamal.NoCursor(saida, principais,
                pontoMm.X, pontoMm.Y, raioPrincipal, declividadeOrigem, origemLateral, anguloOrigem) : null;
            if (captura != null && principal != null)
            {
                // Na ponta ou sobre o próprio tubo, a recusa da extremidade continua visível.
                var proprio = principais.FirstOrDefault(t => t.TuboId == captura.Ponta.TuboId)?.Projetar(pontoMm.X, pontoMm.Y, 0);
                if (principal.Derivacao.TuboId == captura.Ponta.TuboId || (proprio != null &&
                    Medida.Horizontal(pontoMm, proprio.PontoMm) <= Medida.Horizontal(pontoMm, principal.Derivacao.PontoMm) + Medida.Epsilon))
                    principal = null;
                else if (principal.Alternativas.Any(a => soRetoPorque == null || a.EhReta))
                    captura = null;
            }
            var paraReaproveitar = captura != null ? principal : null;
            if (captura != null) principal = null;
            string motivo = null;
            IReadOnlyList<AlternativaRamal> alternativas = captura?.Alternativas ?? principal?.Alternativas ?? (soRetoPorque == null
                ? TracadoRamal.CalcularAlternativas(saida, pontoMm.X, pontoMm.Y, out motivo)
                : TracadoRamal.CalcularReta(saida, pontoMm.X, pontoMm.Y, out motivo));
            if (soRetoPorque != null) alternativas = alternativas.Where(a => a.EhReta).ToArray();
            return new DestinoRamal(captura?.Ponta.PosicaoMm ?? principal?.Derivacao.PontoMm ?? pontoMm, alternativas, captura,
                captura?.Aviso ?? principal?.Aviso ?? soRetoPorque,
                alternativas.Count > 0 ? null : captura?.Recusa ?? principal?.Recusa ?? motivo ?? soRetoPorque + " Só o ramal reto fica disponível.")
                { Principal = principal, _principalParaReaproveitar = paraReaproveitar };
        }

        public static DestinoRamal AvaliarSaidaLateral(DerivacaoRamal origem, double declividade, double minimo,
            IReadOnlyCollection<PontaLivreRamal> pontas, IReadOnlyCollection<TrechoPrincipalRamal> principais,
            Ponto p, double raio, bool capturar, string soRetoPorque, double? diametroRamalMm = null) =>
            AvaliarLateralNoSentido(origem, declividade, minimo, pontas, principais, p, raio, capturar, soRetoPorque, diametroRamalMm, false);

        internal static DestinoRamal AvaliarLateralNoSentido(DerivacaoRamal origem, double declividade, double minimo,
            IReadOnlyCollection<PontaLivreRamal> pontas, IReadOnlyCollection<TrechoPrincipalRamal> principais,
            Ponto p, double raio, bool capturar, string soRetoPorque, double? diametroRamalMm, bool contraEscoamento) =>
            EscolherSaidaLateral(origem, declividade, minimo, p, diametroRamalMm, (saida, angulo) =>
                AvaliarNoSentido(saida, pontas, principais, p, raio, capturar, soRetoPorque, null, contraEscoamento, origem, angulo));

        private static DestinoRamal EscolherSaidaLateral(DerivacaoRamal origem, double declividade, double minimo,
            Ponto p, double? diametroRamalMm, Func<SaidaRamal, double, DestinoRamal> avaliar)
        {
            var opcoes = new List<DestinoRamal>();
            foreach (double angulo in new[] { 45d, 90d })
            {
                var saida = origem.SaidaPara(p.X, p.Y, declividade, minimo, angulo, diametroRamalMm);
                if (saida == null) continue;
                var destino = avaliar(saida, angulo);
                destino.SaidaLateral = saida;
                destino.AnguloNaOrigem = angulo;
                opcoes.Add(destino);
            }
            // Entre as saídas que fecham, acompanha o lado do cursor e prefere o menor número de curvas.
            return opcoes.OrderBy(o => o.Alternativas.Count == 0)
                .ThenBy(o => o.Principal != null)
                .ThenBy(o => o.Alternativas.Count == 0 ? int.MaxValue : o.Alternativas.Min(a => a.Rota.PontosMm.Count))
                .ThenByDescending(o =>
                {
                    var s = o.SaidaLateral;
                    return (s.DirecaoX * (p.X - origem.PontoMm.X) + s.DirecaoY * (p.Y - origem.PontoMm.Y)) /
                        Math.Sqrt(s.DirecaoX * s.DirecaoX + s.DirecaoY * s.DirecaoY);
                }).FirstOrDefault() ?? new DestinoRamal(p, Array.Empty<AlternativaRamal>(), null, null,
                    "A direção e a declividade da principal não permitem a saída do ramal por junção ou tê.");
        }
    }
}
