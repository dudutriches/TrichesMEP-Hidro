using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.ModelagemHidrossanitaria
{
    public enum TipoConexaoSanitaria { Joelho, Transicao, Juncao, Te }

    public sealed class SegmentoConexaoSanitaria
    {
        internal SegmentoConexaoSanitaria(int indice, TrechoSanitario trecho) { IndiceOrigem = indice; Trecho = trecho; }
        public int IndiceOrigem { get; }
        public TrechoSanitario Trecho { get; }
    }

    public sealed class PortaConexaoSanitaria
    {
        internal PortaConexaoSanitaria(int indice, bool inicio, TrechoSanitario t)
        {
            IndiceSegmento = indice; NoInicio = inicio; DnMm = t.DnMm;
            Tipo = t.Tipo; PecaId = t.PecaId; EntradaLateralPelaPeca = !inicio && t.EntradaLateralPelaPeca;
            var vetor = inicio ? TopologiaConexoesSanitarias.Sub(t.FimMm, t.InicioMm) : TopologiaConexoesSanitarias.Sub(t.InicioMm, t.FimMm);
            double mod = Math.Sqrt(TopologiaConexoesSanitarias.Dot(vetor, vetor));
            Direcao = new Ponto(vetor.X / mod, vetor.Y / mod, vetor.Z / mod);
        }
        // A porta lateral sobe a partir do centro com a inclinação da peça, não com a do trecho que chega a ele.
        internal void Inclinar(double declividadeTronco)
        {
            double h = Math.Sqrt(Direcao.X * Direcao.X + Direcao.Y * Direcao.Y), z = declividadeTronco / 100 * Math.Sqrt(.5);
            double mod = Math.Sqrt(1 + z * z);
            Direcao = new Ponto(Direcao.X / h / mod, Direcao.Y / h / mod, z / mod);
        }
        public int IndiceSegmento { get; }
        public bool NoInicio { get; }
        public Ponto Direcao { get; private set; }
        public bool EntradaLateralPelaPeca { get; }
        public double DnMm { get; }
        internal TipoTrechoSanitario Tipo { get; }
        internal int? PecaId { get; }
    }

    public sealed class NoConexaoSanitaria
    {
        internal NoConexaoSanitaria(Ponto ponto, TipoConexaoSanitaria tipo, double angulo, params PortaConexaoSanitaria[] portas)
        {
            PontoMm = ponto; Tipo = tipo; AnguloGraus = angulo; Portas = Array.AsReadOnly(portas);
            Ventilacao = portas.Any(p => p.Tipo == TipoTrechoSanitario.Ventilacao) && portas.Any(p => p.Tipo != TipoTrechoSanitario.Ventilacao);
        }
        public Ponto PontoMm { get; }
        public TipoConexaoSanitaria Tipo { get; }
        public double AnguloGraus { get; }
        public IReadOnlyList<PortaConexaoSanitaria> Portas { get; }
        public bool Ventilacao { get; }
    }

    public sealed class TopologiaConexoesSanitarias
    {
        private const double ToleranciaMm = Medida.Epsilon;
        // Eixos sobrepostos e ângulo da derivação. A quebra em linha usa TracadoRamal.LimiteDeAlinhamentoGraus.
        private const double RetaGraus = 1.0;
        private readonly List<SegmentoConexaoSanitaria> _segmentos = new List<SegmentoConexaoSanitaria>();
        private readonly List<NoConexaoSanitaria> _nos = new List<NoConexaoSanitaria>();
        private readonly List<(PortaConexaoSanitaria Montante,PortaConexaoSanitaria Jusante)> _emendasRetas =
            new List<(PortaConexaoSanitaria,PortaConexaoSanitaria)>();
        private readonly List<string> _pendencias = new List<string>();
        private TopologiaConexoesSanitarias()
        {
            Segmentos = _segmentos.AsReadOnly();
            Nos = _nos.AsReadOnly();
            EmendasRetas = _emendasRetas.AsReadOnly();
            Pendencias = _pendencias.AsReadOnly();
        }
        public IReadOnlyList<SegmentoConexaoSanitaria> Segmentos { get; }
        public IReadOnlyList<NoConexaoSanitaria> Nos { get; }
        public IReadOnlyList<(PortaConexaoSanitaria Montante,PortaConexaoSanitaria Jusante)> EmendasRetas { get; }
        public IReadOnlyList<string> Pendencias { get; }

        public static TopologiaConexoesSanitarias Analisar(IReadOnlyList<TrechoSanitario> trechos)
        {
            if (trechos == null) throw new ArgumentNullException(nameof(trechos));
            var rede = new TopologiaConexoesSanitarias();
            var pontos = new List<(Ponto Ponto, List<PortaConexaoSanitaria> Portas)>();
            var vent = trechos.Where(t => t != null && t.Tipo == TipoTrechoSanitario.Ventilacao).ToArray();
            var tomadas = vent.Where(t => !vent.Any(outro => outro != t && outro.PecaId == t.PecaId &&
                Coincide(outro.FimMm, t.InicioMm))).ToArray();
            var afluentes = trechos.Where(t => t != null && t.Tipo != TipoTrechoSanitario.Ventilacao && t.PecaId.HasValue).ToArray();
            void Porta(Ponto p, PortaConexaoSanitaria porta)
            {
                var lista = pontos.FirstOrDefault(n => Coincide(n.Ponto, p)).Portas;
                if (lista == null) { lista = new List<PortaConexaoSanitaria>(); pontos.Add((p, lista)); }
                lista.Add(porta);
            }
            for (int i = 0; i < trechos.Count; i++)
            {
                var t = trechos[i];
                if (t == null || !Medida.Positivo(t.DnMm) || !Medida.Finito(t.InicioMm) ||
                    !Medida.Finito(t.FimMm) || Coincide(t.InicioMm, t.FimMm))
                { rede._pendencias.Add($"Trecho {i + 1} sem eixo ou DN utilizável para a conexão."); continue; }
                var cortes = new List<(double Estacao, Ponto Ponto)> { (0, t.InicioMm), (1, t.FimMm) };
                if (t.Tipo != TipoTrechoSanitario.Ventilacao)
                {
                    foreach (var v in tomadas.Where(v => CompativelComTomada(t.Tipo, t.PecaId, v.PecaId)))
                        Cortar(t, v.InicioMm, cortes);
                    if (!t.PecaId.HasValue)
                        foreach (var a in afluentes.Where(a => a.Tipo == t.Tipo)) Cortar(t, a.FimMm, cortes);
                }
                cortes.Sort((a,b) => a.Estacao.CompareTo(b.Estacao));
                for (int j = 1; j < cortes.Count; j++)
                {
                    var sub = cortes.Count == 2 ? t : new TrechoSanitario(cortes[j-1].Ponto, cortes[j].Ponto, t.DnMm, t.Uhc, t.Tipo, t.PecaId)
                        { ReducaoExcentricaMedida=j==1 && t.ReducaoExcentricaMedida, JuncaoMedida=t.JuncaoMedida,
                          EntradaLateralPelaPeca=j==cortes.Count-1 && t.EntradaLateralPelaPeca };
                    int indice = rede._segmentos.Count;
                    rede._segmentos.Add(new SegmentoConexaoSanitaria(i, sub));
                    Porta(sub.InicioMm, new PortaConexaoSanitaria(indice, true, sub));
                    Porta(sub.FimMm, new PortaConexaoSanitaria(indice, false, sub));
                }
            }
            foreach (var n in pontos.Where(n => n.Portas.Count > 1))
            {
                double tronco = DeclividadeRamal.MinimoUsual(n.Portas.Max(p => p.DnMm));
                foreach (var porta in n.Portas.Where(p => p.EntradaLateralPelaPeca)) porta.Inclinar(tronco);
                rede.Classificar(n.Ponto, n.Portas, tomadas);
            }
            return rede;
        }

        private static void Cortar(TrechoSanitario t, Ponto ponta, List<(double Estacao, Ponto Ponto)> cortes)
        {
            if (cortes.Any(c => Coincide(c.Ponto, ponta))) return;
            var eixo = Sub(t.FimMm, t.InicioMm);
            double estacao = Dot(Sub(ponta, t.InicioMm), eixo) / Dot(eixo, eixo);
            if (estacao <= 0 || estacao >= 1) return;
            var proj = new Ponto(t.InicioMm.X + estacao * eixo.X, t.InicioMm.Y + estacao * eixo.Y, t.InicioMm.Z + estacao * eixo.Z);
            if (Coincide(proj, ponta)) cortes.Add((estacao, proj));
        }

        private static bool CompativelComTomada(TipoTrechoSanitario rede, int? aparelho, int? ventilado) =>
            rede != TipoTrechoSanitario.Ventilacao && aparelho == ventilado && (ventilado.HasValue || rede == TipoTrechoSanitario.Esgoto);

        private void Classificar(Ponto p, List<PortaConexaoSanitaria> portas, TrechoSanitario[] tomadas)
        {
            // Formar os componentes de mesma rede primeiro, para uma coincidência de ponta entre
            // gordura, serviço e esgoto nunca criar comunicação por intermédio da ventilação.
            var grupos = new List<List<PortaConexaoSanitaria>>();
            var restantes = portas.ToList();
            while (restantes.Count > 0)
            {
                var grupo = new List<PortaConexaoSanitaria> { restantes[0] };
                restantes.RemoveAt(0);
                for (int i = 0; i < grupo.Count; i++)
                    foreach (var outra in restantes.Where(q => MesmoRamal(grupo[i], q)).ToArray())
                    { grupo.Add(outra); restantes.Remove(outra); }
                grupos.Add(grupo);
            }
            foreach (var v in grupos.Where(g => g.Count == 1 && g[0].Tipo == TipoTrechoSanitario.Ventilacao && g[0].NoInicio).ToArray())
            {
                var boca = v[0];
                if (!tomadas.Any(t => t.PecaId == boca.PecaId && Coincide(t.InicioMm, p))) continue;
                var candidatos = grupos.Where(g => g.Any(q => CompativelComTomada(q.Tipo, q.PecaId, boca.PecaId))).ToList();
                if (candidatos.Count == 1 && candidatos[0].Count >= 2)
                { candidatos[0].Add(boca); grupos.Remove(v); }
                else if (candidatos.Count > 0)
                    _pendencias.Add("Tomada de ventilação sem um único ramal passante compatível neste ponto.");
            }
            foreach (var g in grupos.Where(g => g.Count > 1)) CriarNo(p, g);
        }

        private static bool MesmoRamal(PortaConexaoSanitaria a, PortaConexaoSanitaria b)
        {
            if (a.Tipo != b.Tipo || a.IndiceSegmento == b.IndiceSegmento) return false;
            if (a.PecaId == b.PecaId) return a.NoInicio != b.NoInicio;
            if (a.Tipo == TipoTrechoSanitario.Ventilacao) return false;
            // O fim de um braço de aparelho pode chegar ao coletor comum no sentido do escoamento.
            return (a.PecaId == null && !b.NoInicio) || (b.PecaId == null && !a.NoInicio);
        }

        private void CriarNo(Ponto p, List<PortaConexaoSanitaria> g)
        {
            if (g.Count == 2)
            {
                var montante = g.FirstOrDefault(a => !a.NoInicio);
                var jusante = g.FirstOrDefault(a => a.NoInicio);
                if (montante == null || jusante == null)
                { _pendencias.Add("Encontro de duas pontas com sentidos de escoamento incompatíveis."); return; }
                double giro = 180 - Angulo(montante.Direcao, jusante.Direcao);
                if (giro >= 180 - RetaGraus) { _pendencias.Add("Duas portas coincidem com eixos sobrepostos."); return; }
                bool reta = giro <= TracadoRamal.LimiteDeAlinhamentoGraus;
                if (reta && Math.Abs(montante.DnMm - jusante.DnMm) <= ToleranciaMm)
                {
                    _emendasRetas.Add((montante,jusante));
                    return;
                }
                _nos.Add(new NoConexaoSanitaria(p, reta ? TipoConexaoSanitaria.Transicao : TipoConexaoSanitaria.Joelho,
                    giro, montante, jusante));
                return;
            }
            if (g.Count == 3)
            {
                foreach (var montante in g.Where(a => !a.NoInicio))
                foreach (var jusante in g.Where(a => a.NoInicio && a.Tipo == montante.Tipo))
                {
                    if (180 - Angulo(montante.Direcao, jusante.Direcao) > TracadoRamal.LimiteDeAlinhamentoGraus) continue;
                    var ramo = g.Single(r => r != montante && r != jusante);
                    bool vent = ramo.Tipo == TipoTrechoSanitario.Ventilacao && montante.Tipo != ramo.Tipo;
                    if (ramo.NoInicio != vent) continue;
                    double angulo = Angulo(ramo.Direcao, montante.Direcao);
                    if (vent) angulo = Math.Min(angulo, 180 - angulo);
                    if (angulo <= RetaGraus || angulo > 90 + RetaGraus) continue;
                    _nos.Add(new NoConexaoSanitaria(p, angulo >= 90 - RetaGraus ? TipoConexaoSanitaria.Te : TipoConexaoSanitaria.Juncao,
                        angulo, montante, jusante, ramo));
                    return;
                }
            }
            _pendencias.Add($"Nó com {g.Count} portas sem arranjo inequívoco de conexão sanitária.");
        }

        internal static Ponto Sub(Ponto a, Ponto b) => new Ponto(a.X-b.X, a.Y-b.Y, a.Z-b.Z);
        internal static double Dot(Ponto a, Ponto b) => a.X*b.X + a.Y*b.Y + a.Z*b.Z;
        private static double Angulo(Ponto a, Ponto b) => Math.Acos(Math.Max(-1, Math.Min(1, Dot(a,b)))) * 180 / Math.PI;
        private static bool Coincide(Ponto a, Ponto b) { var delta = Sub(a,b); return Dot(delta,delta) <= ToleranciaMm*ToleranciaMm; }
    }
}
