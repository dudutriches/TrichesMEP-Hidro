using System;
using System.Collections.Generic;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.Geometria.Medida;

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
            var vetor = inicio ? Diferenca(t.FimMm, t.InicioMm) : Diferenca(t.InicioMm, t.FimMm);
            double mod = Math.Sqrt(ProdutoEscalar(vetor, vetor));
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
            bool temAr = false, temRamal = false;
            for (int i = 0; i < portas.Length; i++)
            {
                if (portas[i].Tipo == TipoTrechoSanitario.Ventilacao) temAr = true;
                else temRamal = true;
            }
            Ventilacao = temAr && temRamal;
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
        private readonly List<SegmentoConexaoSanitaria> _segmentos;
        private readonly List<NoConexaoSanitaria> _nos;
        private readonly List<(PortaConexaoSanitaria Montante,PortaConexaoSanitaria Jusante)> _emendasRetas =
            new List<(PortaConexaoSanitaria,PortaConexaoSanitaria)>();
        private readonly List<string> _pendencias = new List<string>();
        private TopologiaConexoesSanitarias(int quantidade)
        {
            _segmentos = new List<SegmentoConexaoSanitaria>(quantidade);
            _nos = new List<NoConexaoSanitaria>(quantidade);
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
            var rede = new TopologiaConexoesSanitarias(trechos.Count);
            var pontos = new List<(Ponto Ponto, List<PortaConexaoSanitaria> Portas)>(trechos.Count * 2);
            var cortes = new List<(double Estacao, Ponto Ponto)>(4);
            ColetarTomadasEAfluentes(trechos, out var tomadas, out var afluentes);
            for (int i = 0; i < trechos.Count; i++)
                rede.SegmentarTrecho(i, trechos[i], tomadas, afluentes, cortes, pontos);
            for (int i = 0; i < pontos.Count; i++)
            {
                var n = pontos[i];
                if (n.Portas.Count < 2) continue;
                InclinarPortasLaterais(n.Portas);
                rede.Classificar(n.Ponto, n.Portas, tomadas);
            }
            return rede;
        }

        private static void ColetarTomadasEAfluentes(IReadOnlyList<TrechoSanitario> trechos,
            out List<TrechoSanitario> tomadas, out List<TrechoSanitario> afluentes)
        {
            tomadas = new List<TrechoSanitario>(2);
            afluentes = new List<TrechoSanitario>(trechos.Count);
            for (int i = 0; i < trechos.Count; i++)
            {
                var t = trechos[i];
                if (t == null) continue;
                if (t.Tipo == TipoTrechoSanitario.Ventilacao)
                {
                    if (!TemVentilacaoAnterior(trechos, t)) tomadas.Add(t);
                }
                else if (t.PecaId.HasValue) afluentes.Add(t);
            }
        }

        private static bool TemVentilacaoAnterior(IReadOnlyList<TrechoSanitario> trechos, TrechoSanitario t)
        {
            for (int i = 0; i < trechos.Count; i++)
            {
                var outro = trechos[i];
                if (outro != null && outro != t && outro.Tipo == TipoTrechoSanitario.Ventilacao &&
                    outro.PecaId == t.PecaId && Coincide(outro.FimMm, t.InicioMm)) return true;
            }
            return false;
        }

        private void SegmentarTrecho(int i, TrechoSanitario t, List<TrechoSanitario> tomadas, List<TrechoSanitario> afluentes,
            List<(double Estacao, Ponto Ponto)> cortes, List<(Ponto Ponto, List<PortaConexaoSanitaria> Portas)> pontos)
        {
            if (t == null || !Medida.Positivo(t.DnMm) || !Medida.Finito(t.InicioMm) ||
                !Medida.Finito(t.FimMm) || Coincide(t.InicioMm, t.FimMm))
            { _pendencias.Add($"Trecho {i + 1} sem eixo ou DN utilizável para a conexão."); return; }
            cortes.Clear();
            cortes.Add((0, t.InicioMm));
            cortes.Add((1, t.FimMm));
            AdicionarCortesNoTrecho(t, tomadas, afluentes, cortes);
            for (int j = 1; j < cortes.Count; j++)
            {
                var sub = cortes.Count == 2 ? t : new TrechoSanitario(cortes[j-1].Ponto, cortes[j].Ponto, t.DnMm, t.Uhc, t.Tipo, t.PecaId)
                {
                    ReducaoExcentricaMedida = j == 1 && t.ReducaoExcentricaMedida, JuncaoMedida = t.JuncaoMedida,
                    PortaLateralMm = j == cortes.Count - 1 ? t.PortaLateralMm : 0
                };
                int indice = _segmentos.Count;
                _segmentos.Add(new SegmentoConexaoSanitaria(i, sub));
                RegistrarPorta(pontos, sub.InicioMm, new PortaConexaoSanitaria(indice, true, sub));
                RegistrarPorta(pontos, sub.FimMm, new PortaConexaoSanitaria(indice, false, sub));
            }
        }

        private static void AdicionarCortesNoTrecho(TrechoSanitario t, List<TrechoSanitario> tomadas,
            List<TrechoSanitario> afluentes, List<(double Estacao, Ponto Ponto)> cortes)
        {
            if (t.Tipo == TipoTrechoSanitario.Ventilacao) return;
            for (int i = 0; i < tomadas.Count; i++)
                if (CompativelComTomada(t.Tipo, t.PecaId, tomadas[i].PecaId))
                    Cortar(t, tomadas[i].InicioMm, cortes);
            if (!t.PecaId.HasValue)
                for (int i = 0; i < afluentes.Count; i++)
                    if (afluentes[i].Tipo == t.Tipo) Cortar(t, afluentes[i].FimMm, cortes);
            if (cortes.Count > 2) cortes.Sort((a, b) => a.Estacao.CompareTo(b.Estacao));
        }

        private static void RegistrarPorta(List<(Ponto Ponto, List<PortaConexaoSanitaria> Portas)> pontos,
            Ponto p, PortaConexaoSanitaria porta)
        {
            for (int i = 0; i < pontos.Count; i++)
            {
                if (!Coincide(pontos[i].Ponto, p)) continue;
                pontos[i].Portas.Add(porta);
                return;
            }
            pontos.Add((p, new List<PortaConexaoSanitaria>(3) { porta }));
        }

        private static void InclinarPortasLaterais(List<PortaConexaoSanitaria> portas)
        {
            double dn = portas[0].DnMm;
            for (int i = 1; i < portas.Count; i++)
                dn = Math.Max(dn, portas[i].DnMm);
            double tronco = DeclividadeRamal.MinimoUsual(dn);
            for (int i = 0; i < portas.Count; i++)
                if (portas[i].EntradaLateralPelaPeca) portas[i].Inclinar(tronco);
        }

        private static void Cortar(TrechoSanitario t, Ponto ponta, List<(double Estacao, Ponto Ponto)> cortes)
        {
            for (int i = 0; i < cortes.Count; i++)
                if (Coincide(cortes[i].Ponto, ponta)) return;
            var eixo = Diferenca(t.FimMm, t.InicioMm);
            double estacao = ProdutoEscalar(Diferenca(ponta, t.InicioMm), eixo) / ProdutoEscalar(eixo, eixo);
            if (estacao <= 0 || estacao >= 1) return;
            var proj = new Ponto(t.InicioMm.X + estacao * eixo.X, t.InicioMm.Y + estacao * eixo.Y, t.InicioMm.Z + estacao * eixo.Z);
            if (Coincide(proj, ponta)) cortes.Add((estacao, proj));
        }

        private static bool CompativelComTomada(TipoTrechoSanitario rede, int? aparelho, int? ventilado) =>
            rede != TipoTrechoSanitario.Ventilacao && aparelho == ventilado && (ventilado.HasValue || rede == TipoTrechoSanitario.Esgoto);

        private void Classificar(Ponto p, List<PortaConexaoSanitaria> portas, List<TrechoSanitario> tomadas)
        {
            if (portas.Count == 2 && MesmoRamal(portas[0], portas[1]))
            {
                CriarNoDeDuasPortas(p, portas[0], portas[1]);
                return;
            }
            // Formar os componentes de mesma rede primeiro, para uma coincidência de ponta entre
            // gordura, serviço e esgoto nunca criar comunicação por intermédio da ventilação.
            var grupos = AgruparPorRamal(portas);
            AssociarTomadasAosGrupos(p, grupos, tomadas);
            for (int i = 0; i < grupos.Count; i++)
                if (grupos[i].Count > 1) CriarNo(p, grupos[i]);
        }

        private static List<List<PortaConexaoSanitaria>> AgruparPorRamal(List<PortaConexaoSanitaria> restantes)
        {
            // A lista temporária deste ponto é consumida na ordem original das portas.
            var grupos = new List<List<PortaConexaoSanitaria>>(restantes.Count);
            while (restantes.Count > 0)
            {
                var grupo = new List<PortaConexaoSanitaria>(Math.Min(3, restantes.Count)) { restantes[0] };
                restantes.RemoveAt(0);
                for (int i = 0; i < grupo.Count; i++)
                    for (int j = 0; j < restantes.Count; j++)
                    {
                        if (!MesmoRamal(grupo[i], restantes[j])) continue;
                        grupo.Add(restantes[j]);
                        restantes.RemoveAt(j--);
                    }
                grupos.Add(grupo);
            }
            return grupos;
        }

        private void AssociarTomadasAosGrupos(Ponto p, List<List<PortaConexaoSanitaria>> grupos,
            List<TrechoSanitario> tomadas)
        {
            for (int i = 0; i < grupos.Count; i++)
            {
                var grupo = grupos[i];
                if (grupo.Count != 1 || !EhPontoDeTomada(p, grupo[0], tomadas)) continue;
                var boca = grupo[0];
                int indice = IndiceUnicoGrupoCompativel(grupos, boca, out bool temCandidato);
                if (indice >= 0 && grupos[indice].Count >= 2)
                {
                    grupos[indice].Add(boca);
                    grupos.RemoveAt(i--);
                }
                else if (temCandidato)
                    _pendencias.Add("Tomada de ventilação sem um único ramal passante compatível neste ponto.");
            }
        }

        private static bool EhPontoDeTomada(Ponto p, PortaConexaoSanitaria boca, List<TrechoSanitario> tomadas)
        {
            if (boca.Tipo != TipoTrechoSanitario.Ventilacao || !boca.NoInicio) return false;
            for (int i = 0; i < tomadas.Count; i++)
                if (tomadas[i].PecaId == boca.PecaId && Coincide(tomadas[i].InicioMm, p)) return true;
            return false;
        }

        private static int IndiceUnicoGrupoCompativel(List<List<PortaConexaoSanitaria>> grupos,
            PortaConexaoSanitaria boca, out bool temCandidato)
        {
            int indice = -1;
            temCandidato = false;
            for (int i = 0; i < grupos.Count; i++)
            {
                if (!GrupoAceitaTomada(grupos[i], boca)) continue;
                if (temCandidato) return -1;
                temCandidato = true;
                indice = i;
            }
            return indice;
        }

        private static bool GrupoAceitaTomada(List<PortaConexaoSanitaria> grupo, PortaConexaoSanitaria boca)
        {
            for (int i = 0; i < grupo.Count; i++)
                if (CompativelComTomada(grupo[i].Tipo, grupo[i].PecaId, boca.PecaId)) return true;
            return false;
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
                CriarNoDeDuasPortas(p, g[0], g[1]);
                return;
            }
            if (g.Count == 3 && TentarCriarNoDeTresPortas(p, g)) return;
            _pendencias.Add($"Nó com {g.Count} portas sem arranjo inequívoco de conexão sanitária.");
        }

        private void CriarNoDeDuasPortas(Ponto p, PortaConexaoSanitaria a, PortaConexaoSanitaria b)
        {
            if (a.NoInicio == b.NoInicio)
            { _pendencias.Add("Encontro de duas pontas com sentidos de escoamento incompatíveis."); return; }
            var montante = a.NoInicio ? b : a;
            var jusante = a.NoInicio ? a : b;
            double giro = 180 - Angulo(montante.Direcao, jusante.Direcao);
            if (giro >= 180 - RetaGraus) { _pendencias.Add("Duas portas coincidem com eixos sobrepostos."); return; }
            bool reta = giro <= TracadoRamal.LimiteDeAlinhamentoGraus;
            if (reta && Math.Abs(montante.DnMm - jusante.DnMm) <= ToleranciaMm)
            {
                _emendasRetas.Add((montante, jusante));
                return;
            }
            _nos.Add(new NoConexaoSanitaria(p, reta ? TipoConexaoSanitaria.Transicao : TipoConexaoSanitaria.Joelho,
                giro, montante, jusante));
        }

        private bool TentarCriarNoDeTresPortas(Ponto p, List<PortaConexaoSanitaria> g)
        {
            for (int i = 0; i < g.Count; i++)
            {
                var montante = g[i];
                if (montante.NoInicio) continue;
                for (int j = 0; j < g.Count; j++)
                {
                    var jusante = g[j];
                    if (!jusante.NoInicio || jusante.Tipo != montante.Tipo) continue;
                    if (180 - Angulo(montante.Direcao, jusante.Direcao) > TracadoRamal.LimiteDeAlinhamentoGraus) continue;
                    // Os três índices distintos somam 0 + 1 + 2.
                    if (TentarClassificarDerivacao(p, montante, jusante, g[3 - i - j])) return true;
                }
            }
            return false;
        }

        private bool TentarClassificarDerivacao(Ponto p, PortaConexaoSanitaria montante,
            PortaConexaoSanitaria jusante, PortaConexaoSanitaria ramo)
        {
            bool vent = ramo.Tipo == TipoTrechoSanitario.Ventilacao && montante.Tipo != ramo.Tipo;
            if (ramo.NoInicio != vent) return false;
            double angulo = Angulo(ramo.Direcao, montante.Direcao);
            if (vent) angulo = Math.Min(angulo, 180 - angulo);
            if (angulo <= RetaGraus || angulo > 90 + RetaGraus) return false;
            _nos.Add(new NoConexaoSanitaria(p, angulo >= 90 - RetaGraus ? TipoConexaoSanitaria.Te : TipoConexaoSanitaria.Juncao,
                angulo, montante, jusante, ramo));
            return true;
        }

        private static double Angulo(Ponto a, Ponto b) => Math.Acos(Math.Max(-1, Math.Min(1, ProdutoEscalar(a,b)))) * 180 / Math.PI;
        private static bool Coincide(Ponto a, Ponto b) { var delta = Diferenca(a,b); return ProdutoEscalar(delta,delta) <= ToleranciaMm*ToleranciaMm; }
    }
}
