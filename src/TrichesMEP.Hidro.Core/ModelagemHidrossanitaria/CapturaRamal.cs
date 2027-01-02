using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.TextoTracadoRamal;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    public enum DirecaoFluxoBoca { Indefinida, Entrada, Saida }

    /// <summary>Ponta livre de um tubo ou peça. TuboId identifica o elemento que tem a boca.</summary>
    public sealed class PontaLivreRamal
    {
        public PontaLivreRamal(int tuboId, int conectorId, Ponto posicaoMm, Ponto direcao, double diametroMm, int sistemaId)
        {
            TuboId = tuboId; ConectorId = conectorId; PosicaoMm = posicaoMm; Direcao = direcao;
            DiametroMm = diametroMm; SistemaId = sistemaId;
        }

        public static PontaLivreRamal DePeca(int pecaId, int conectorId, Ponto posicaoMm, Ponto direcao, double diametroMm,
            int sistemaId, DirecaoFluxoBoca fluxo) =>
            new PontaLivreRamal(pecaId, conectorId, posicaoMm, direcao, diametroMm, sistemaId)
                { BocaDePeca = true, Fluxo = fluxo };

        public bool BocaDePeca { get; internal set; }
        public DirecaoFluxoBoca Fluxo { get; internal set; }
        public int TuboId { get; }
        public int ConectorId { get; }
        public Ponto PosicaoMm { get; }
        /// <summary>Unitária e para fora do elemento, como o eixo do conector.</summary>
        public Ponto Direcao { get; }
        public double DiametroMm { get; }
        public int SistemaId { get; }
    }

    /// <summary>Resultado de apontar o ramal para uma ponta livre: as rotas que chegam alinhadas a ela ou o motivo
    /// da recusa. Não muda DN nem cota. Na ponta aceita, só o último trecho de cada rota muda de declividade, para
    /// terminar na cota dela (até ToleranciaMm), e o aviso diz com quanto ele chega.</summary>
    public sealed class CapturaRamal
    {
        // Metade em planta e metade na cota: juntas cabem no que a montagem aceita entre conectores.
        private const double ToleranciaMm = TracadoRamal.ToleranciaDeLigacaoMm / 2;
        private const double AlcancePx = 12;

        // Etapas de Avaliar na ordem em que ela confere: entre pontas na mesma posição vale a aceita e, entre recusas, a que
        // chegou mais longe. A ponta de frente sem avanço para o desvio em S passou da direção que a virada não passou.
        private enum Etapa { OutroSistema, OutroDiametro, OutroFluxo, SemRota, ForaDoEixo, OutraDirecao, DeFrenteSemDesvio, OutraCota,
            SemRotaNaCota, Desalinhada, AceitaComTransicao, Aceita }

        private readonly Etapa _etapa;

        private CapturaRamal(PontaLivreRamal ponta, IReadOnlyList<AlternativaRamal> alternativas, string recusa, string aviso,
            Etapa etapa = Etapa.Aceita)
        {
            Ponta = ponta; Alternativas = alternativas; Recusa = recusa; Aviso = aviso; _etapa = etapa;
        }

        public PontaLivreRamal Ponta { get; }
        public IReadOnlyList<AlternativaRamal> Alternativas { get; }
        /// <summary>Nulo quando a ponta pode receber o ramal.</summary>
        public string Recusa { get; }
        /// <summary>Cota da chegada calculada menos a cota da ponta, quando o fechamento falha por altura.</summary>
        public double? DesnivelDeChegadaMm { get; private set; }
        /// <summary>Ajuste que a ligação fará e que o usuário precisa ver antes de confirmar; nulo quando não há.</summary>
        public string Aviso { get; }

        /// <summary>Alcance da captura em torno do cursor, medido em pixels lógicos e nunca menor que um diâmetro do tubo.</summary>
        public static double RaioMm(double diametroMm, double escalaDaTela, double mmPorPixel) =>
            Math.Max(diametroMm, AlcancePx * escalaDaTela * mmPorPixel);

        public static PontaLivreRamal MaisProxima(IEnumerable<PontaLivreRamal> pontas, double xMm, double yMm, double raioMm)
        {
            PontaLivreRamal melhor = null;
            foreach (PontaLivreRamal ponta in pontas)
            {
                double distancia = Modulo(ponta.PosicaoMm.X - xMm, ponta.PosicaoMm.Y - yMm);
                if (distancia <= raioMm) { melhor = ponta; raioMm = distancia; }
            }
            return melhor;
        }

        /// <summary>Captura sob o cursor: a ponta mais próxima dentro do raio. Havendo outras na mesma posição em planta
        /// (tubo vertical solto sobre a ponta de um coletor, tubos empilhados), vale a que pode receber o ramal; se
        /// nenhuma pode, a recusa da que chegou mais longe na validação. Nulo quando não há ponta no raio.</summary>
        public static CapturaRamal NoCursor(SaidaRamal saida, IReadOnlyCollection<PontaLivreRamal> pontas, double xMm, double yMm,
            double raioMm) => NoCursorNoSentido(saida, pontas, xMm, yMm, raioMm, false);

        internal static CapturaRamal NoCursorNoSentido(SaidaRamal saida, IReadOnlyCollection<PontaLivreRamal> pontas,
            double xMm, double yMm, double raioMm, bool contraEscoamento)
        {
            PontaLivreRamal perto = MaisProxima(pontas, xMm, yMm, raioMm);
            if (perto == null) return null;
            return pontas
                .Where(p => Modulo(p.PosicaoMm.X - perto.PosicaoMm.X, p.PosicaoMm.Y - perto.PosicaoMm.Y) <= ToleranciaMm)
                .Select(p => AvaliarNoSentido(saida, p, contraEscoamento)).OrderByDescending(c => c._etapa).First();
        }

        public static CapturaRamal Avaliar(SaidaRamal saida, PontaLivreRamal ponta) => AvaliarNoSentido(saida, ponta, false);

        internal static CapturaRamal AvaliarNoSentido(SaidaRamal saida, PontaLivreRamal ponta, bool contraEscoamento)
        {
            CapturaRamal Recusar(Etapa etapa, string motivo) => new CapturaRamal(ponta, Array.Empty<AlternativaRamal>(), motivo, null, etapa);
            Ponto alvo = ponta.PosicaoMm, origemMm = saida.OrigemMm;
            double diametroMm = saida.DiametroMm, declividadePercentual = saida.DeclividadePercentual;
            if (ponta.SistemaId != saida.SistemaId) return Recusar(Etapa.OutroSistema, "A ponta pertence a outro sistema de tubulação.");
            var transicao = new TransicaoRamal(diametroMm, ponta.DiametroMm, contraEscoamento);
            if (!transicao.Permitida)
                return Recusar(Etapa.OutroDiametro, $"A ponta é DN {Numero(ponta.DiametroMm)} e o ramal é DN {Numero(diametroMm)}. O traçado não insere redução.");
            string recusa = TracadoRamal.RecusaDeFluxo(ponta.Fluxo, origem: false, contraEscoamento);
            if (recusa != null) return Recusar(Etapa.OutroFluxo, recusa);

            var rotas = TracadoRamal.CalcularAlternativas(saida, alvo.X, alvo.Y, out _);
            const string semRota = "Não há rota até esta ponta com os trechos mínimos de tubo e conexão.";
            if (rotas.Count == 0) return Recusar(Etapa.SemRota, semRota);
            Ponto fim = rotas[0].Rota.PontosMm.Last();
            // Quase alinhada, a rota livre é projetada na reta da saída e passaria ao lado da ponta.
            double fora = Modulo(fim.X - alvo.X, fim.Y - alvo.Y);
            if (fora > ToleranciaMm)
                return Recusar(Etapa.ForaDoEixo, $"A ponta está {Centimetros(fora)} fora do eixo da saída: pouco para um desvio a 45° e demais para um trecho reto.");

            bool emPlanta = Modulo(ponta.Direcao.X, ponta.Direcao.Y) >= TracadoRamal.HorizontalMinimo;
            double cossenoMinimo = ponta.BocaDePeca && !transicao.Necessaria ? TracadoRamal.CossenoEmPeca : TracadoRamal.CossenoDeAlinhamento;
            var alinhadas = rotas.Where(a => EmPlanta(Chegada(a.Rota), ponta.Direcao) >= cossenoMinimo).ToArray();
            if (!emPlanta || alinhadas.Length == 0)
                // Ponta de frente para a saída: a direção está certa, o que não coube foi o desvio em S até o eixo dela.
                return emPlanta && EmPlanta(new Ponto(saida.DirecaoX, saida.DirecaoY, 0), ponta.Direcao) >= cossenoMinimo
                    ? Recusar(Etapa.DeFrenteSemDesvio, semRota)
                    : Recusar(Etapa.OutraDirecao, "O ramal chegaria em outra direção: a ponta precisa estar de frente para a chegada, em linha com a saída ou a 45° dela.");

            // No desenho contra o fluxo, as cotas já estão refletidas. Nos dois sentidos,
            // o centro da ponta fica acima do centro do ramal quando os fundos coincidem.
            double cota = alvo.Z;
            bool peloFundo = transicao.Necessaria && Math.Abs(fim.Z - cota) > ToleranciaMm &&
                Math.Abs(fim.Z - cota + transicao.ExcentricidadeMaximaMm) <= ToleranciaMm;
            if (peloFundo) cota -= transicao.ExcentricidadeMaximaMm;
            double acima = fim.Z - cota;
            if (Math.Abs(acima) > ToleranciaMm)
            {
                double necessaria = (origemMm.Z - alvo.Z) / rotas[0].Rota.ComprimentoHorizontalMm * 100;
                string cotas = necessaria > 0 ? $"Só {Numero(necessaria)}% chegariam nela."
                    : alvo.Z > origemMm.Z ? "Ela está acima da saída." : "Ela está na mesma cota da saída.";
                string ajuste = acima < 0 ? $" Para manter {Numero(declividadePercentual)}% nesta rota, eleve a tubulação afluente em {Centimetros(-acima)}." : "";
                var recusada = Recusar(Etapa.OutraCota, $"Com {Numero(declividadePercentual)}% o ramal chega {Centimetros(Math.Abs(acima))} {(acima > 0 ? "acima" : "abaixo")} da ponta. " +
                    cotas + ajuste);
                recusada.DesnivelDeChegadaMm = acima;
                return recusada;
            }

            // Mirar a cota de encaixe evita que o Revit incline o tubo e tire a curva anterior dos 45°.
            var exatas = alinhadas.Select(a => TracadoRamal.AteACota(a, cota, saida.ComprimentoMinimoMm)).Where(a => a != null).ToArray();
            if (exatas.Length == 0) return Recusar(Etapa.SemRotaNaCota, semRota);
            return ConferirEncaixe(ponta, transicao, peloFundo, exatas, cossenoMinimo);
        }

        private static CapturaRamal ConferirEncaixe(PontaLivreRamal ponta, TransicaoRamal transicao, bool peloFundo,
            AlternativaRamal[] exatas, double cossenoMinimo)
        {
            // Cada rota exata chega com a declividade do seu último trecho.
            var unidas = exatas.Where(a => NoEspaco(Chegada(a.Rota), ponta.Direcao) >= cossenoMinimo).ToArray();
            Ponto chegada = Chegada((unidas.Length > 0 ? unidas : exatas)[0].Rota);
            double inclinacao = ponta.Direcao.Z / Modulo(ponta.Direcao.X, ponta.Direcao.Y) * 100, chegando = -chegada.Z / Modulo(chegada.X, chegada.Y) * 100;
            string peca = transicao.Necessaria ? "transição" : "luva";
            string medidas = $"A ponta segue a {Numero(inclinacao)}% e o ramal chega a {Numero(chegando)}%";
            if (unidas.Length == 0)
            {
                string motivo = ponta.BocaDePeca && !transicao.Necessaria
                    ? $"{medidas}. O encaixe na boca da peça aceita até {Numero(TracadoRamal.LimiteDeAlinhamentoEmPecaGraus)}°."
                    : $"{medidas}: a {peca} exige os dois tubos alinhados.";
                return new CapturaRamal(ponta, unidas, motivo, null, Etapa.Desalinhada);
            }
            string ajusteAngular = Math.Abs(inclinacao - chegando) <= 0.05 ? null
                : ponta.BocaDePeca && !transicao.Necessaria ? $"{medidas}. Encaixe direto na boca da peça."
                : $"{medidas}: a {peca} acompanha a ponta e o último tubo se ajusta a ela.";
            return new CapturaRamal(ponta, unidas, null, transicao.Avisar(ajusteAngular, peloFundo),
                transicao.Necessaria ? Etapa.AceitaComTransicao : Etapa.Aceita);
        }

        // Direção unitária do último trecho, no sentido do escoamento.
        private static Ponto Chegada(RotaRamal rota)
        {
            Ponto a = rota.PontosMm[rota.PontosMm.Count - 2], b = rota.PontosMm[rota.PontosMm.Count - 1];
            double x = b.X - a.X, y = b.Y - a.Y, z = b.Z - a.Z, m = Math.Sqrt(x * x + y * y + z * z);
            return new Ponto(x / m, y / m, z / m);
        }

        // Cosseno, no espaço, entre a chegada e o sentido de entrada na ponta (oposto ao eixo dela).
        private static double NoEspaco(Ponto chegada, Ponto direcaoDaPonta) =>
            -(chegada.X * direcaoDaPonta.X + chegada.Y * direcaoDaPonta.Y + chegada.Z * direcaoDaPonta.Z);

        // Cosseno, em planta, entre a chegada e o sentido de entrada na ponta (oposto ao eixo dela).
        private static double EmPlanta(Ponto chegada, Ponto direcaoDaPonta) =>
            -(chegada.X * direcaoDaPonta.X + chegada.Y * direcaoDaPonta.Y)
            / (Modulo(chegada.X, chegada.Y) * Modulo(direcaoDaPonta.X, direcaoDaPonta.Y));

        private static double Modulo(double x, double y) => Math.Sqrt(x * x + y * y);
    }
}
