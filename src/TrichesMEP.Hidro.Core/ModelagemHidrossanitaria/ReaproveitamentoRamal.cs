using System;
using System.Collections.Generic;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.TextoTracadoRamal;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    /// <summary>O extremo de montante permanece no mesmo lugar. DirecaoDaLigacao aponta do
    /// conector de montante para dentro do tubo, ou ao longo do tubo quando essa ponta está livre.</summary>
    public sealed class UltimoTrechoRamal
    {
        public UltimoTrechoRamal(int tuboId, int portaLivre, Ponto fixaMm, Ponto livreMm, Ponto direcaoDaLigacao,
            double diametroMm, int sistemaId, double comprimentoMinimoMm, int vizinhoId = -1, int portaVizinha = -1)
            : this(tuboId, portaLivre, fixaMm, livreMm, direcaoDaLigacao, diametroMm, sistemaId, comprimentoMinimoMm,
                vizinhoId, portaVizinha, false) { }

        public UltimoTrechoRamal(int tuboId, int portaLivre, Ponto fixaMm, Ponto livreMm, Ponto direcaoDaLigacao,
            double diametroMm, int sistemaId, double comprimentoMinimoMm, int vizinhoId, int portaVizinha, bool bocaFixaDePeca)
        {
            BocaFixaDePeca = bocaFixaDePeca;
            TuboId = tuboId; PortaLivre = portaLivre; FixaMm = fixaMm; LivreMm = livreMm; DirecaoDaLigacao = direcaoDaLigacao;
            DiametroMm = diametroMm; SistemaId = sistemaId; ComprimentoMinimoMm = comprimentoMinimoMm;
            VizinhoId = vizinhoId; PortaVizinha = portaVizinha;
        }

        public int TuboId { get; }
        public int PortaLivre { get; }
        public Ponto FixaMm { get; }
        public Ponto LivreMm { get; }
        public Ponto DirecaoDaLigacao { get; }
        public double DiametroMm { get; }
        public int SistemaId { get; }
        public double ComprimentoMinimoMm { get; }
        public int VizinhoId { get; }
        public int PortaVizinha { get; }
        public bool BocaFixaDePeca { get; }
        internal double CossenoDaLigacao => BocaFixaDePeca ? TracadoRamal.CossenoEmPeca : TracadoRamal.CossenoDeAlinhamento;
    }

    public sealed class ReaproveitamentoRamal
    {
        private CapturaPrincipalRamal _captura;
        private AlternativaRamal[] _desvioVertical;
        public const string IdDesvioVertical = "desvio-vertical-2x45";
        private ReaproveitamentoRamal(UltimoTrechoRamal tubo, DerivacaoRamal destino) { Tubo = tubo; Destino = destino; }

        public UltimoTrechoRamal Tubo { get; }
        public DerivacaoRamal Destino { get; }
        public IReadOnlyList<AlternativaRamal> Alternativas => _desvioVertical ?? _captura?.Alternativas ?? Array.Empty<AlternativaRamal>();
        public string Recusa { get; private set; }
        public double DeclividadeNecessariaPercentual { get; private set; }

        public static ReaproveitamentoRamal Avaliar(UltimoTrechoRamal tubo, DerivacaoRamal destino, double declividadePedida)
        {
            var plano = new ReaproveitamentoRamal(tubo, destino);
            plano.Recusa = plano.Calcular(declividadePedida);
            return plano;
        }

        private string Calcular(double pedida)
        {
            if (Tubo == null || Destino == null || !Medida.Positivo(pedida) || !Medida.Finito(Tubo.FixaMm) ||
                !Medida.Finito(Tubo.LivreMm) || !Medida.Finito(Tubo.DirecaoDaLigacao) ||
                !Medida.Positivo(Tubo.DiametroMm) || !Medida.Positivo(Tubo.ComprimentoMinimoMm))
                return "Selecione um último tubo reto com uma ponta livre.";
            if (Tubo.TuboId == Destino.TuboId || Tubo.SistemaId != Destino.SistemaId)
                return "A principal precisa ser outro tubo do mesmo sistema da afluente.";
            if (Tubo.DiametroMm > Destino.DiametroMm + TracadoRamal.ToleranciaDeDnMm)
                return "O diâmetro da principal é menor que o do último tubo.";
            Ponto eixo = Tubo.DirecaoDaLigacao;
            double h = Math.Sqrt(eixo.X * eixo.X + eixo.Y * eixo.Y);
            if (!Medida.Positivo(h)) return "A ligação de montante não tem direção em planta.";
            var saida = new SaidaRamal(Tubo.FixaMm, eixo.X, eixo.Y, Tubo.SistemaId, Tubo.DiametroMm, pedida, Tubo.ComprimentoMinimoMm) { BocaDePeca = Tubo.BocaFixaDePeca };
            double original = -100 * eixo.Z / h;
            _captura = CapturaPrincipalRamal.Avaliar(saida, Destino, original);
            double horizontal = Medida.Horizontal(Tubo.FixaMm, Destino.PontoMm);
            if (!Medida.Positivo(horizontal)) return _captura.Recusa ?? "Falta comprimento entre a ponta fixa e a principal.";
            double queda = Tubo.FixaMm.Z - Destino.PontoMm.Z;
            DeclividadeNecessariaPercentual = 100 * queda / horizontal;
            double teto = Math.Max(5, pedida);
            if (Tubo.VizinhoId == -1 && Alternativas.Count == 0 && DeclividadeNecessariaPercentual >= pedida &&
                DeclividadeNecessariaPercentual <= teto)
            {
                // A posição da ponta oposta continua fixa, mas uma extremidade ainda solta pode girar em
                // planta e em elevação. Nenhuma direção de uma luva de montante precisa ser conservada.
                var apontada = new SaidaRamal(Tubo.FixaMm, Destino.PontoMm.X - Tubo.FixaMm.X, Destino.PontoMm.Y - Tubo.FixaMm.Y,
                    Tubo.SistemaId, Tubo.DiametroMm, pedida, Tubo.ComprimentoMinimoMm);
                var livre = CapturaPrincipalRamal.Avaliar(apontada, Destino, DeclividadeNecessariaPercentual);
                if (livre.Alternativas.Count > 0) _captura = livre;
            }
            if (Alternativas.Count > 0) return null;
            if (Destino.Trecho.DeclividadePercentual < 0.1 ||
                Math.Min(Medida.Horizontal(Destino.Trecho.InicioMm, Destino.PontoMm),
                    Medida.Horizontal(Destino.Trecho.FimMm, Destino.PontoMm)) + Medida.Epsilon <
                    Math.Max(2 * Destino.DiametroMm, Tubo.ComprimentoMinimoMm)) return _captura.Recusa;
            double tolerancia = saida.LimiteDeAlinhamentoGraus * Math.PI / 180;
            double maximo = Tubo.VizinhoId == -1 ? teto : Math.Min(teto, 100 * Math.Tan(Math.Atan(original / 100) + tolerancia));
            double minimo = Tubo.VizinhoId == -1 ? pedida : Math.Max(pedida, 100 * Math.Tan(Math.Atan(original / 100) - tolerancia));
            if (minimo > maximo) return _captura.Recusa;
            double residual = queda - horizontal * Math.Max(minimo, Math.Min(maximo, DeclividadeNecessariaPercentual)) / 100;
            if (residual > TracadoRamal.ToleranciaDeLigacaoMm)
            {
                var desvio = DesvioVertical45.Calcular(Tubo, Destino, pedida);
                if (desvio != null)
                {
                    _desvioVertical = new[] { desvio };
                    return null;
                }
            }
            if (Math.Abs(residual) <= TracadoRamal.ToleranciaDeLigacaoMm) return _captura.Recusa;
            return CapturaPrincipalRamal.OrientarCotaAfluente(residual) +
                " A estimativa considera a reta da ponta fixa até o eixo da principal. Confira a medida na boca da conexão.";
        }

        public string AvisoPara(AlternativaRamal alternativa)
        {
            var p = alternativa.Rota.PontosMm;
            if (alternativa.Id == IdDesvioVertical)
            {
                double h = Medida.Horizontal(p[1], p[2]), queda = p[1].Z - p[2].Z;
                string montante = Tubo.VizinhoId == -1 ? $"A ponta de montante do tubo {Tubo.TuboId} fica no lugar."
                    : $"A ligação de montante do tubo {Tubo.TuboId} é preservada.";
                return $"{montante} A diagonal mede {Centimetros(Math.Sqrt(h * h + queda * queda))} entre eixos " +
                    $"e vence {Centimetros(queda)} de desnível. Entrada e saída a {Numero(alternativa.Rota.DeclividadePercentual)}%.";
            }
            double diferenca = Medida.Horizontal(p[0], p[1]) - Medida.Horizontal(Tubo.FixaMm, Tubo.LivreMm);
            string ajuste = Math.Abs(diferenca) < 1 ? "mantém o comprimento em planta" :
                (diferenca > 0 ? "prolonga" : "encurta") + $" {Centimetros(Math.Abs(diferenca))} até o eixo da conexão";
            return $"Reaproveita o tubo {Tubo.TuboId}, {ajuste}, com a ponta de montante fixa. " + _captura.AvisoPara(alternativa);
        }

        /// <summary>Para aplicar a validação de cada tubo à sua própria inclinação no desvio vertical.</summary>
        public IReadOnlyList<RotaRamal> TrechosDoDesvioVertical(AlternativaRamal alternativa)
        {
            if (_desvioVertical == null || alternativa != _desvioVertical[0])
                throw new ArgumentException("O desvio vertical não corresponde a este reaproveitamento.");
            var r = alternativa.Rota;
            var trechos = new RotaRamal[3];
            for (int i = 0; i < trechos.Length; i++)
            {
                Ponto a = r.PontosMm[i], b = r.PontosMm[i + 1];
                double queda = i == 1 ? 100 * Math.Tan(Math.Atan(r.DeclividadePercentual / 100) + Math.PI / 4)
                    : r.DeclividadePercentual;
                trechos[i] = new RotaRamal(new[] { a, b }, r.DiametroMm, queda);
            }
            return trechos;
        }
    }
}
