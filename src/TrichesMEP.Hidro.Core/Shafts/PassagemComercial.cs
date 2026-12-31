using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using static TrichesMEP.Hidro.Core.Geometria.Medida;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.ContornoImplantacao;

namespace TrichesMEP.Hidro.Core.Shafts
{
    // Verifica o traçado contínuo, inclusive o trecho entre a última célula e o tubo de descida.
    internal sealed class PassagemComercial
    {
        private readonly ObstaculosDoTubo _dados;
        private readonly EixoDoDesvio _eixo;
        private readonly double _cota;
        private readonly RegiaoEmPlanta _reserva;
        private readonly double _rebaixo;
        private readonly Dictionary<string, double> _paredes = new();

        /// <summary>Confere só o traçado que a opção já tem.</summary>
        internal bool Repetir { private get; set; }

        internal PassagemComercial(OpcaoDeTransicao opcao, int indice, ObstaculosDoTubo dados)
        {
            _dados = dados;
            _reserva = new RegiaoEmPlanta(opcao.Local.Local.Retangulo);
            _rebaixo = opcao.RebaixoMm;
            _eixo = opcao.Simulacao.Eixos[indice];
            // O primeiro giro pode ter saído dentro do vazio. Teste também a altura livre sob as nervuras.
            _cota = opcao.Local.Descida.Caminho.Analisado.Pavimento.LajesDoTeto
                .Where(l => l.Categoria == CategoriaDoPrisma.Laje).Select(l => l.FundoMm - dados.AlcanceMm)
                .Append(_eixo.Pontos[0].Z).Min();
            // Um contato lateral já existente pode ser reduzido sem que o centro do tubo cruze a parede.
            var pontos = _eixo.Pontos;
            for (int i = 1; i < pontos.Count; i++)
                foreach (var parede in dados.ParedesLeves(pontos[i].Z))
                    if (parede.Regiao.Cobre(pontos[i - 1], pontos[i], dados.RaioMm))
                    {
                        _paredes.TryGetValue(parede.Referencia, out double antes);
                        _paredes[parede.Referencia] = antes + Dentro(parede.Regiao, pontos[i - 1], pontos[i]);
                    }
        }

        internal IEnumerable<IReadOnlyList<Ponto>> Opcoes(Ponto inicio, Ponto fim, Ponto face, double recuo, bool exigirRecuo,
            bool? somenteContorno)
        {
            if (Repetir) { yield return _eixo.Pontos; yield break; }
            // Antes de gastar tentativas com contornos, esgote as soluções simples nas cotas disponíveis.
            foreach (var contorno in TracadoComercial.Etapas(_eixo, somenteContorno))
            foreach (var cota in Cotas())
            {
                if (recuo > 0)
                    foreach (var t in TracadoComercial.Opcoes(_eixo, inicio, fim, face, cota, recuo, contorno)) yield return t;
                if (!exigirRecuo)
                    foreach (var t in TracadoComercial.Opcoes(_eixo, inicio, fim, face, cota, 0, contorno)) yield return t;
            }
        }

        // A laje mais baixa pode estar longe do trajeto. Se a grade desce mais que o limite de 1° do traçado
        // comercial, teste também a altura logo depois do primeiro degrau, com as mesmas conferências e tentativas.
        private IEnumerable<double> Cotas()
        {
            yield return _cota;
            var pontos = _eixo.Pontos;
            if (pontos[0].Z == _cota) yield break;
            yield return pontos[0].Z;
            double maxima = Math.Tan(Math.PI / 180);
            for (int i = 1; i < pontos.Count; i++)
            {
                var a = pontos[i - 1];
                var b = pontos[i];
                if (b.Z <= _cota + Epsilon || a.Z - b.Z <= maxima * Horizontal(a, b) + Epsilon) continue;
                yield return b.Z;
                yield break;
            }
        }

        private static double Dentro(RegiaoEmPlanta regiao, Ponto a, Ponto b)
        {
            if (Horizontal(a, b) <= Epsilon) return 0;
            double inicio = 0, total = 0;
            foreach (double fim in regiao.Cruzamentos(a, b).OrderBy(t => t).Append(1.0))
            {
                if (regiao.Contem(Somar(a, Vetor(a, b), (inicio + fim) / 2))) total += fim - inicio;
                inicio = fim;
            }
            return total * Horizontal(a, b);
        }

        // As tentativas da mesma fila compartilham a altura de partida, inclusive quando falta espaço.
        private readonly Dictionary<(double, double, double), double> _partidas = new();

        private double SobraNaPartida(Ponto ponto)
        {
            var chave = (ponto.X, ponto.Y, ponto.Z);
            if (_partidas.TryGetValue(chave, out double sobra)) return sobra;
            sobra = double.PositiveInfinity;
            return _partidas[chave] = Cabe(ponto, ponto, ref sobra) ? sobra : double.NegativeInfinity;
        }

        internal Rota Conferir(IReadOnlyList<Ponto> pontos)
        {
            double comprimento = 0, sobra = pontos.Count > 1 ? SobraNaPartida(pontos[0]) : double.PositiveInfinity;
            if (double.IsNegativeInfinity(sobra)) return null;
            var paredes = new Dictionary<string, double>();
            var vigas = new List<string>();
            for (int i = 1; i < pontos.Count; i++)
            {
                var a = pontos[i - 1];
                var b = pontos[i];
                double d = Horizontal(a, b);
                if (d < EspacoEntreCurvas.MinimoMm(_eixo.Prumada.DnDoDesvioMm, i - 1, pontos.Count - 1) - Epsilon) return null;
                comprimento += d;
                var fim = i < pontos.Count - 1 ? b : Borda(a, b);
                if (!Cabe(b, fim, ref sobra)) return null;
                foreach (var o in _dados.Todos)
                {
                    if (o.PassaPorCima(b.Z)) continue;
                    if (o.SoPorBaixo)
                    {
                        if (fim.Z - o.EixoMinimoMm >= sobra || !o.Regiao.Cobre(a, fim, _dados.AlcanceMm)) continue;
                        sobra = fim.Z - o.EixoMinimoMm;
                        if (sobra < -_rebaixo - Epsilon) return null;
                    }
                    else if ((a.Z > o.EixoMaximoMm + Epsilon || o.Estrutura != null) &&
                        o.Regiao.Cobre(a, b, _dados.AlcanceMm))
                    {
                        if (a.Z > o.EixoMaximoMm + Epsilon) return null;
                        vigas.Add(o.Estrutura);
                    }
                }
                foreach (var parede in _dados.ParedesLeves(b.Z))
                {
                    if (!parede.Regiao.Cobre(a, b, _dados.RaioMm)) continue;
                    if (!_paredes.TryGetValue(parede.Referencia, out double antes)) return null;
                    paredes.TryGetValue(parede.Referencia, out double anterior);
                    double dentro = anterior + Dentro(parede.Regiao, a, b);
                    if (antes <= Epsilon && dentro > Epsilon || dentro > antes + _dados.RaioMm) return null;
                    paredes[parede.Referencia] = dentro;
                }
            }
            // Só vale medir a cobertura do percurso inteiro quando ele já passou pelos obstáculos.
            for (int i = 1; i < pontos.Count; i++)
                if (!_dados.SobOTeto(pontos[i - 1], pontos[i])) return null;
            return new Rota(pontos, comprimento, sobra, vigas.Distinct().ToList(), paredes.Keys.ToList());
        }

        private Ponto Borda(Ponto a, Ponto b)
        {
            if (_reserva.Contem(a)) return a;
            double t = _reserva.Cruzamentos(a, b).DefaultIfEmpty(1).Min();
            return new Ponto(a.X + t * (b.X - a.X), a.Y + t * (b.Y - a.Y), a.Z + t * (b.Z - a.Z));
        }

        private bool Cabe(Ponto p, Ponto ate, ref double sobra)
        {
            var laje = _dados.EixoSobALaje(p, _dados.AlcanceMm);
            var forro = _dados.EixoSobreOForro(ate);
            if (laje.Origem == OrigemDaMedida.Ausente || forro.Origem == OrigemDaMedida.Ausente) return false;
            sobra = Math.Min(sobra, ate.Z - forro.ValorMm);
            return p.Z <= laje.ValorMm + Epsilon && sobra >= -_rebaixo - Epsilon;
        }

        internal static bool CabeNaFila(LocalDeShaft local, IReadOnlyList<TuboDaDescida> fila)
        {
            for (int i = 0; i < fila.Count; i++)
            {
                double raio = PosicoesNaLaje.RaioDaBolsaMm(fila[i]);
                var centro = Vetor(local.Centro, fila[i].Centro);
                if (Math.Abs(Dot(centro, local.Direcao)) + raio > local.Dimensoes.LarguraMm / 2 + Epsilon ||
                    Math.Abs(Cross(centro, local.Direcao)) + raio > local.Dimensoes.ProfundidadeMm / 2 + Epsilon) return false;
                for (int j = 0; j < i; j++)
                    if (Horizontal(fila[i].Centro, fila[j].Centro) + Epsilon < PosicoesNaLaje.EntreEixosMm(fila[i], fila[j])) return false;
            }
            return true;
        }

        // O pluvial e a ventilação ocupam as pontas mesmo quando não há rota horizontal para eles.
        internal static bool InterceptaVertical(EixoDoDesvio eixo, IEnumerable<TuboDaDescida> fila, bool partida)
        {
            double z = (partida ? eixo.Pontos.First() : eixo.Pontos.Last()).Z;
            var pontos = eixo.Tracado3D;
            double nivel = (partida ? pontos.First() : pontos.Last()).Z;
            foreach (var t in fila.Where(t => t.Rede == RedeDaPrumada.Pluvial || t.Rede == RedeDaPrumada.Ventilacao))
            {
                var a = new Ponto(t.Centro.X, t.Centro.Y, z);
                var b = new Ponto(t.Centro.X, t.Centro.Y, nivel);
                double limite = PosicoesNaLaje.RaioDaBolsaMm(t) +
                    PosicoesNaLaje.RaioDaBolsaMm(eixo.Prumada.DnDoDesvioMm, eixo.Prumada.DiametroExternoDoDesvioMm);
                for (int i = 1; i < pontos.Count; i++)
                    if (InterferenciaSanitaria.DistanciaQuadrada(a, b, pontos[i - 1], pontos[i]) < limite * limite) return true;
            }
            return false;
        }
    }
}
