using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.TextoTracadoRamal;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    public sealed class ColunaPrumadaRamal
    {
        public ColunaPrumadaRamal(double xMm, double yMm, int sistemaId, bool ehVentilacao, IEnumerable<TrechoColunaRamal> trechos)
        {
            XMm = xMm; YMm = yMm; SistemaId = sistemaId; EhVentilacao = ehVentilacao;
            Trechos = trechos.OrderBy(t => t.BaseMm).ThenBy(t => t.TuboId).ToArray();
        }

        public double XMm { get; }
        public double YMm { get; }
        public int SistemaId { get; }
        public bool EhVentilacao { get; }
        public IReadOnlyList<TrechoColunaRamal> Trechos { get; }
        internal Ponto Eixo => new Ponto(XMm, YMm, 0);
    }

    public sealed class TrechoColunaRamal
    {
        public TrechoColunaRamal(int tuboId, double baseMm, double topoMm, double diametroMm, bool editavel,
            IEnumerable<double> cotasTomadasMm = null, MedidaEntradaPrumadaRamal entrada45 = null,
            MedidaEntradaPrumadaRamal entrada90 = null, int tipoPrumadaId = 0, int sistemaId = 0)
        {
            TuboId = tuboId; BaseMm = baseMm; TopoMm = topoMm; DiametroMm = diametroMm; Editavel = editavel;
            CotasTomadasMm = cotasTomadasMm?.ToArray() ?? Array.Empty<double>();
            Entrada45 = entrada45; Entrada90 = entrada90; TipoPrumadaId = tipoPrumadaId; SistemaId = sistemaId;
        }

        public int TuboId { get; }
        public double BaseMm { get; }
        public double TopoMm { get; }
        public double DiametroMm { get; }
        public bool Editavel { get; }
        public IReadOnlyList<double> CotasTomadasMm { get; }
        public MedidaEntradaPrumadaRamal Entrada45 { get; }
        public MedidaEntradaPrumadaRamal Entrada90 { get; }
        public int TipoPrumadaId { get; }
        public int SistemaId { get; }

        internal string Restricao(double dn)
        {
            if (DiametroMm + TracadoRamal.ToleranciaDeDnMm < dn)
                return $"A prumada é DN {Numero(DiametroMm)}, menor que o ramal DN {Numero(dn)}.";
            return Editavel ? null : "O segmento da prumada precisa estar desafixado, fora de grupo e com nível de referência.";
        }

        public string ConferirCorte(double z, double dn, out double? maisProximo)
        {
            double margem = EncaminhamentoVentilacao.MargemNasPontas(Math.Max(DiametroMm, dn));
            double distancia = EncaminhamentoVentilacao.EspacamentoEntreChegadas(DiametroMm);
            double minimo = BaseMm + margem, maximo = TopoMm - margem;
            bool Dentro(double cota) => cota >= minimo - Medida.Epsilon && cota <= maximo + Medida.Epsilon;
            bool Livre(double cota) => CotasTomadasMm.All(t => Math.Abs(t - cota) >= distancia - Medida.Epsilon);
            maisProximo = null;
            if (Dentro(z) && Livre(z)) return null;
            // O corte mais próximo está em um limite do segmento ou de uma faixa ocupada por tomada.
            maisProximo = CotasTomadasMm.SelectMany(t => new[] { t - distancia, t + distancia })
                .Concat(new[] { minimo, maximo }).Where(c => Dentro(c) && Livre(c))
                .OrderBy(c => Math.Abs(c - z)).Cast<double?>().FirstOrDefault();
            if (z < BaseMm || z > TopoMm)
                return "Com esta queda, a chegada fica " + (z < BaseMm ? "abaixo da base" : "acima do topo") + " do segmento da prumada.";
            if (!Dentro(z))
                return $"Na prumada, o corte precisa de 2 × DN ({Centimetros(margem)}) livres até cada extremidade ou conexão.";
            return $"Na prumada, o corte precisa ficar a 3 × DN ({Centimetros(distancia)}) de cada tomada existente.";
        }
    }

    /// <summary>Do centro do corte até a boca que recebe o ramal, já incluída a redução quando necessária.</summary>
    public sealed class MedidaEntradaPrumadaRamal
    {
        public MedidaEntradaPrumadaRamal(double raioBocaMm, double desnivelBocaMm, bool usaReducao = false)
        {
            RaioBocaMm = raioBocaMm; DesnivelBocaMm = desnivelBocaMm; UsaReducao = usaReducao;
            if (!Medida.Positivo(raioBocaMm) || !Medida.Finito(desnivelBocaMm))
                MotivoFalha = "As medidas da boca na prumada são inválidas.";
        }

        public MedidaEntradaPrumadaRamal(string motivoFalha) =>
            MotivoFalha = motivoFalha ?? "O catálogo não oferece esta entrada na prumada.";

        public bool Suportado => MotivoFalha == null;
        public double RaioBocaMm { get; }
        public double DesnivelBocaMm { get; }
        public bool UsaReducao { get; }
        public string MotivoFalha { get; }
    }

    public sealed class PlanoChegadaPrumadaRamal
    {
        internal PlanoChegadaPrumadaRamal(TrechoColunaRamal trecho, Ponto eixo, Ponto boca, Ponto? vertice, MedidaEntradaPrumadaRamal medida)
        {
            TuboId = trecho.TuboId; DiametroColunaMm = trecho.DiametroMm;
            CentroMm = new Ponto(eixo.X, eixo.Y, boca.Z - medida.DesnivelBocaMm);
            BocaMm = boca; VerticeMm = vertice; UsaReducao = medida.UsaReducao;
        }

        public int TuboId { get; }
        public double DiametroColunaMm { get; }
        public int AnguloNominalGraus => VerticeMm.HasValue ? 45 : 90;
        public Ponto CentroMm { get; }
        public Ponto BocaMm { get; }
        public Ponto? VerticeMm { get; }
        public double ZCentroCorteMm => CentroMm.Z;
        public double ZBocaMm => BocaMm.Z;
        public double ProjecaoDiagonalMm => VerticeMm.HasValue ? Medida.Horizontal(VerticeMm.Value, BocaMm) : 0;
        public bool UsaReducao { get; }
    }

    public sealed class CapturaPrumadaRamal
    {
        private readonly List<AlternativaRamal> _alternativas = new List<AlternativaRamal>();
        private CapturaPrumadaRamal() { }

        public IReadOnlyList<AlternativaRamal> Alternativas => _alternativas.AsReadOnly();
        public string Recusa { get; private set; }
        public double? ZChegadaMm { get; private set; }
        public double? ZAlvoColunaMm { get; private set; }

        internal static CapturaPrumadaRamal Avaliar(SaidaRamal saida, ColunaPrumadaRamal coluna, bool contra, string soRetoPorque,
            Func<TrechoColunaRamal, int, MedidaEntradaPrumadaRamal> medir)
        {
            var captura = new CapturaPrumadaRamal();
            captura.Recusa = captura.Calcular(saida, coluna, contra, soRetoPorque, medir);
            return captura;
        }

        private string Calcular(SaidaRamal saida, ColunaPrumadaRamal coluna, bool contra, string soRetoPorque,
            Func<TrechoColunaRamal, int, MedidaEntradaPrumadaRamal> medir)
        {
            if (coluna.SistemaId != saida.SistemaId) return "A prumada pertence a outro sistema de tubulação.";
            if (coluna.EhVentilacao) return "Para ligar a ventilação à coluna vertical na altura da junção, use Conectar Prumada.";
            if (contra) return "Desmarque Contra o escoamento para descarregar o ramal na prumada.";
            if (coluna.Trechos.Count == 0) return "A prumada não tem segmento disponível.";
            string motivo;
            var rotas = soRetoPorque == null
                ? TracadoRamal.CalcularAlternativas(saida, coluna.XMm, coluna.YMm, out motivo)
                : TracadoRamal.CalcularReta(saida, coluna.XMm, coluna.YMm, out motivo);
            if (rotas.Count == 0) return motivo ?? soRetoPorque;
            if (Medida.Horizontal(rotas[0].Rota.PontosMm.Last(), coluna.Eixo) > Medida.Epsilon)
                return "O trecho reto passa ao lado do eixo da prumada. Ajuste o alinhamento ou abra espaço para o desvio.";
            if (Math.Atan(saida.DeclividadePercentual / 100) > TracadoRamal.LimiteDeAlinhamentoEmPecaGraus * Math.PI / 180 + 1e-12)
                return $"A inclinação do ramal excede os {Numero(TracadoRamal.LimiteDeAlinhamentoEmPecaGraus)}° de encaixe na peça.";
            double z = rotas[0].Rota.PontosMm.Last().Z;
            var ordenados = coluna.Trechos.OrderBy(t => Math.Max(0, Math.Max(t.BaseMm - z, z - t.TopoMm))).ToArray();
            string impedimentoLocal = ordenados[0].Restricao(saida.DiametroMm);
            var compativeis = ordenados.Where(t => t.Restricao(saida.DiametroMm) == null).ToArray();
            if (compativeis.Length == 0) return impedimentoLocal;
            foreach (var rota in rotas)
            {
                if (soRetoPorque == null) Procurar(rota, saida, coluna, compativeis, 45, medir);
                Procurar(rota, saida, coluna, compativeis, 90, medir);
            }
            if (_alternativas.Count == 0)
                return (impedimentoLocal == null ? "" : impedimentoLocal + " ") +
                    (Recusa ?? "O catálogo não oferece junção ou tê compatível para a prumada.");
            ZChegadaMm = ZAlvoColunaMm = null;
            return null;
        }

        private void Procurar(AlternativaRamal rota, SaidaRamal saida, ColunaPrumadaRamal coluna, TrechoColunaRamal[] trechos,
            int angulo, Func<TrechoColunaRamal, int, MedidaEntradaPrumadaRamal> medir)
        {
            foreach (var trecho in trechos)
            {
                var medida = (angulo == 45 ? trecho.Entrada45 : trecho.Entrada90) ?? medir?.Invoke(trecho, angulo);
                if (medida == null) continue;
                if (!medida.Suportado) { Recusa ??= medida.MotivoFalha; continue; }
                var plano = CalcularPlano(rota.Rota, saida, coluna.Eixo, trecho, angulo, medida);
                if (plano == null)
                {
                    if (!ZChegadaMm.HasValue) Recusa = $"O último trecho é curto para a entrada de {angulo}° na prumada.";
                    continue;
                }
                var motivo = trecho.ConferirCorte(plano.ZCentroCorteMm, saida.DiametroMm, out var proximo);
                if (motivo != null)
                {
                    RegistrarRecusa(plano, motivo, proximo, trecho);
                    continue;
                }
                var pontos = rota.Rota.PontosMm.ToArray();
                pontos[pontos.Length - 1] = plano.VerticeMm ?? plano.BocaMm;
                var aproximacao = new RotaRamal(pontos, saida.DiametroMm, saida.DeclividadePercentual);
                _alternativas.Add(new AlternativaRamal($"{rota.Id}-prumada-{angulo}", rota.Nome, aproximacao) { ChegadaPrumada = plano });
                return;
            }
        }

        // A descida não pertence à RotaRamal, cujos trechos têm todos a mesma declividade.
        private static PlanoChegadaPrumadaRamal CalcularPlano(RotaRamal rota, SaidaRamal saida, Ponto eixo, TrechoColunaRamal trecho,
            int angulo, MedidaEntradaPrumadaRamal medida)
        {
            var pontos = rota.PontosMm;
            var fim = pontos[pontos.Count - 1];
            var anterior = pontos[pontos.Count - 2];
            double livre = Medida.Horizontal(anterior, fim);
            double recuo = angulo == 45 ? Math.Max(3 * saida.DiametroMm, 2 * saida.ComprimentoMinimoMm) / Math.Sqrt(2) : 0;
            double raio = medida.RaioBocaMm + recuo;
            if (livre - raio < saida.ComprimentoMinimoMm - Medida.Epsilon) return null;
            double x = (anterior.X - fim.X) / livre, y = (anterior.Y - fim.Y) / livre;
            double z = fim.Z + raio * rota.DeclividadePercentual / 100;
            var boca = new Ponto(eixo.X + medida.RaioBocaMm * x, eixo.Y + medida.RaioBocaMm * y, z - recuo);
            Ponto? vertice = angulo == 45 ? new Ponto(eixo.X + raio * x, eixo.Y + raio * y, z) : (Ponto?)null;
            return new PlanoChegadaPrumadaRamal(trecho, eixo, boca, vertice, medida);
        }

        private double _ajusteMinimoMm = double.PositiveInfinity;

        private void RegistrarRecusa(PlanoChegadaPrumadaRamal plano, string motivo, double? proximo, TrechoColunaRamal trecho)
        {
            double erro = Math.Abs(proximo.GetValueOrDefault(double.PositiveInfinity) - plano.ZCentroCorteMm);
            if (ZAlvoColunaMm.HasValue && erro >= _ajusteMinimoMm) return;
            _ajusteMinimoMm = erro;
            Recusa = motivo;
            ZChegadaMm = plano.ZBocaMm;
            // Sem intervalo livre, o corte compara com o limite físico mais próximo.
            ZAlvoColunaMm = proximo + (plano.ZBocaMm - plano.ZCentroCorteMm) ??
                (plano.ZBocaMm < (trecho.BaseMm + trecho.TopoMm) / 2 ? trecho.BaseMm : trecho.TopoMm);
        }
    }
}
