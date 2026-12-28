using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using static TrichesMEP.Hidro.Core.Geometria.Medida;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Um eixo de estudo em milímetros, do nível superior até a descida no nível analisado.</summary>
    public sealed class EixoDoDesvio
    {
        private readonly List<Ponto> _tracado = new List<Ponto>();
        private readonly List<double> _raios = new List<double>();
        private readonly double _minX, _maxX, _minY, _maxY, _bolsa;

        internal EixoDoDesvio(PrumadaDeEntrada prumada, Rota rota, TuboDaDescida tubo, PavimentoLido piso,
            double descidaDaCurvaMm, List<string> avisos, ObstaculosDoTubo obstaculos, LocalDeShaft shaft,
            IReadOnlyList<TuboDaDescida> tubos)
        {
            Prumada = prumada;
            _bolsa = PosicoesNaLaje.RaioDaBolsaMm(prumada.DnDoDesvioMm, prumada.DiametroExternoDoDesvioMm);
            RaioDaCurvaMm = Math.Max(descidaDaCurvaMm, prumada.DiametroExternoDoDesvioMm / 2);
            var pontos = new List<Ponto>();
            foreach (var p in rota.Pontos)
                if (pontos.Count == 0 || Comprimento(pontos.Last(), p) > Epsilon) pontos.Add(p);
            Ponto fim = pontos.Last();
            ComplementoMm = Horizontal(fim, tubo.Centro);
            if (ComplementoMm > Epsilon)
                pontos.Add(new Ponto(tubo.Centro.X, tubo.Centro.Y, fim.Z - ComplementoMm * prumada.DeclividadePercentual / 100));
            int anteriores = avisos.Count;
            if (pontos.Any(p => p.Z < piso.NivelMm - Epsilon || p.Z > piso.NivelAcimaMm + Epsilon))
                avisos.Add($"{prumada.Nome} tem cota de eixo fora do pavimento.");
            if (pontos.Zip(pontos.Skip(1), (a, b) => FaltaQueda(a, b, prumada.DeclividadePercentual)).Any(f => f))
                avisos.Add($"{prumada.Nome} tem trecho com queda inferior à declividade informada.");
            else if (obstaculos != null)
            {
                int antes = pontos.Count;
                double rebaixo = Math.Max(0, -rota.SobraMm);
                RemoverQuebra(pontos, 1, obstaculos, rota, rebaixo);
                if (ComplementoMm > Epsilon) RemoverQuebra(pontos, pontos.Count - 2, obstaculos, rota, rebaixo);
                AjustouPontas = antes != pontos.Count;
            }
            var vertices = ComVerticais(pontos, piso);
            if (!Arredondar(vertices))
            {
                var ajuste = new List<Ponto>(pontos);
                if (obstaculos != null && anteriores == avisos.Count &&
                    AcomodarCurvas(ajuste, piso, obstaculos, rota, shaft, tubos))
                {
                    pontos = ajuste;
                    AjustouPontas = true;
                }
                else
                {
                    avisos.Add($"{prumada.Nome} sem trecho suficiente para a curva estimada. Confira o encaixe das conexões.");
                    Limpar();
                    foreach (Ponto p in vertices) Acrescentar(p);
                }
            }
            Pontos = pontos.AsReadOnly();
            QuedaMm = pontos[0].Z - pontos.Last().Z;
            PercursoMm = pontos.Zip(pontos.Skip(1), Horizontal).Sum();
            Tracado3D = _tracado.AsReadOnly();
            // A maioria dos pares fica longe em planta. Inclua as bolsas e a flecha das cordas no descarte rápido.
            double margem = _raios.Count == 0 ? _bolsa : Math.Max(_bolsa, _raios.Max());
            _minX = _minY = double.PositiveInfinity;
            _maxX = _maxY = double.NegativeInfinity;
            foreach (var p in _tracado)
            {
                _minX = Math.Min(_minX, p.X - margem);
                _maxX = Math.Max(_maxX, p.X + margem);
                _minY = Math.Min(_minY, p.Y - margem);
                _maxY = Math.Max(_maxY, p.Y + margem);
            }
        }

        public PrumadaDeEntrada Prumada { get; }
        /// <summary>Vértices teóricos da rota, inclusive o encontro com o tubo de descida.</summary>
        public IReadOnlyList<Ponto> Pontos { get; }
        /// <summary>Eixo com as duas verticais e, se couberem, as curvas em cordas.</summary>
        public IReadOnlyList<Ponto> Tracado3D { get; }
        public double ComplementoMm { get; }
        public bool AjustouPontas { get; }
        public double PercursoMm { get; }
        public double QuedaMm { get; }
        public double RaioDaCurvaMm { get; }
        public int Curvas { get; private set; }

        private static List<Ponto> ComVerticais(List<Ponto> pontos, PavimentoLido piso)
        {
            var vertices = new List<Ponto>(pontos);
            if (Math.Abs(piso.NivelAcimaMm - pontos[0].Z) > Epsilon)
                vertices.Insert(0, new Ponto(pontos[0].X, pontos[0].Y, piso.NivelAcimaMm));
            var fim = pontos.Last();
            if (Math.Abs(fim.Z - piso.NivelMm) > Epsilon)
                vertices.Add(new Ponto(fim.X, fim.Y, piso.NivelMm));
            return vertices;
        }

        private bool AcomodarCurvas(List<Ponto> pontos, PavimentoLido piso, ObstaculosDoTubo dados, Rota rota,
            LocalDeShaft shaft, IReadOnlyList<TuboDaDescida> tubos)
        {
            if (pontos.Count < 3) return false;
            double rebaixo = Math.Max(0, -rota.SobraMm);
            double queda = Prumada.DeclividadePercentual / 100;
            // A primeira célula pode obrigar duas curvas a dividir poucos centímetros de tubo.
            if (Horizontal(pontos[0], pontos[1]) <= AlturasDoPavimento.CelulaDaGradeMm + Epsilon)
            {
                var a = pontos[0];
                var b = pontos[2];
                var inicio = new Ponto(a.X, a.Y, Math.Min(a.Z, b.Z + Horizontal(a, b) * queda));
                if (Livre(inicio, b, dados, rota, rebaixo, conferirRaio: true))
                {
                    pontos[0] = inicio;
                    pontos.RemoveAt(1);
                    if (Arredondar(ComVerticais(pontos, piso))) return true;
                }
            }
            int i = pontos.Count - 2;
            if (i < 1 || ComplementoMm <= Epsilon || Horizontal(pontos[i], pontos.Last()) > 2 * RaioDaCurvaMm)
                return false;

            var alvo = pontos.Last();
            var regiao = new RegiaoEmPlanta(shaft.Retangulo);
            if (!regiao.Contem(alvo)) return false;
            // Se a célula já está dentro da reserva, a última reta pode ir até a descida.
            var de = pontos[i - 1];
            if (regiao.Contem(pontos[i]) &&
                Horizontal(pontos[i], ContornoImplantacao.Projetar(pontos[i], de, alvo)) <= dados.RaioMm &&
                ChegadaLivre(de, alvo, regiao, dados, rota, rebaixo))
            {
                var anterior = pontos[i];
                pontos.RemoveAt(i);
                if (Arredondar(ComVerticais(pontos, piso))) return true;
                pontos.Insert(i, anterior);
            }
            return ChegarDeFrente(pontos, piso, dados, rota, shaft, tubos, regiao);
        }

        private bool ChegarDeFrente(List<Ponto> pontos, PavimentoLido piso, ObstaculosDoTubo dados, Rota rota,
            LocalDeShaft shaft, IReadOnlyList<TuboDaDescida> tubos, RegiaoEmPlanta regiao)
        {
            int i = pontos.Count - 2;
            var de = pontos[i - 1];
            var alvo = pontos.Last();
            double rebaixo = Math.Max(0, -rota.SobraMm);
            double queda = Prumada.DeclividadePercentual / 100;
            // Reserva duas tangências na perpendicular à face. O tubo mais distante vira antes do vizinho.
            var normal = new Ponto(shaft.Direcao.Y, -shaft.Direcao.X, 0);
            var rumo = Diferenca(de, alvo);
            double lado = Math.Sign(ProdutoEscalar(rumo, shaft.Direcao));
            double espaco = tubos.Max(t => lado * ProdutoEscalar(Diferenca(t.Centro, alvo), shaft.Direcao));
            double avanco = 2 * RaioDaCurvaMm + espaco / 2;
            double distancia = ProdutoEscalar(rumo, normal);
            if (Math.Abs(distancia) <= avanco) return false;
            var alinhado = Somar(alvo, normal, Math.Sign(distancia) * avanco);
            // Uma quina de parede pode pegar a lateral do tubo. Antecipa a curva no trecho reto já conferido.
            int tentativas = i > 1 && tubos.Count > 1 ? 3 : 0;
            for (int n = 0; n <= tentativas; n++)
            {
                var inicio = de;
                if (n > 0)
                {
                    double recuo = n * shaft.Dimensoes.LarguraMm;
                    double trecho = Horizontal(de, pontos[i - 2]);
                    if (trecho <= recuo) break;
                    inicio = Somar(de, Diferenca(pontos[i - 2], de), recuo / trecho);
                    // Sai em esquadro com a face quando a primeira célula deixou os tubos convergindo.
                    if (i == 2)
                    {
                        var emEsquadro = AlinharSaida(pontos[0], inicio, normal, shaft.Direcao);
                        if (Livre(pontos[0], emEsquadro, dados, rota, rebaixo, conferirRaio: true)) inicio = emEsquadro;
                    }
                }
                var curva = new Ponto(alinhado.X, alinhado.Y, inicio.Z - Horizontal(inicio, alinhado) * queda);
                var fim = new Ponto(alvo.X, alvo.Y, curva.Z - avanco * queda);
                if (fim.Z < piso.NivelMm || !Livre(inicio, curva, dados, rota, rebaixo, conferirRaio: true) ||
                    !ChegadaLivre(curva, fim, regiao, dados, rota, rebaixo)) continue;
                pontos[i - 1] = inicio;
                pontos[i] = curva;
                pontos[i + 1] = fim;
                if (Arredondar(ComVerticais(pontos, piso))) return true;
            }
            return false;
        }

        private static Ponto AlinharSaida(Ponto origem, Ponto curva, Ponto normal, Ponto direcao)
        {
            var trecho = Diferenca(origem, curva);
            double lateral = ProdutoEscalar(trecho, direcao), frontal = ProdutoEscalar(trecho, normal);
            double limite = AlturasDoPavimento.CelulaDaGradeMm / 2;
            if (Math.Abs(lateral) <= limite) return Somar(curva, direcao, lateral);
            return Math.Abs(frontal) <= limite ? Somar(curva, normal, frontal) : curva;
        }

        private bool ChegadaLivre(Ponto curva, Ponto fim, RegiaoEmPlanta regiao, ObstaculosDoTubo dados, Rota rota, double rebaixo)
        {
            // Como na última célula, o forro termina na borda do shaft. A estrutura vale até o tubo.
            double fracao = regiao.Contem(curva) ? 0 : regiao.Cruzamentos(curva, fim).DefaultIfEmpty(1).Min();
            var borda = Somar(curva, Diferenca(fim, curva), fracao);
            return Livre(curva, fim, dados, rota, rebaixo, borda, conferirRaio: true);
        }

        // A primeira e a última célula podem criar uma quina fictícia de poucos centímetros.
        // Mantém ambas as cotas e só une as retas quando a nova passagem cabe com o mesmo rebaixo.
        private void RemoverQuebra(List<Ponto> pontos, int i, ObstaculosDoTubo dados, Rota rota, double rebaixo)
        {
            if (i <= 0 || i >= pontos.Count - 1) return;
            var a = pontos[i - 1];
            var b = pontos[i];
            var c = pontos[i + 1];
            double meiaDiagonal = AlturasDoPavimento.CelulaDaGradeMm / Math.Sqrt(2);
            if (Horizontal(b, ContornoImplantacao.Projetar(b, a, c)) <= meiaDiagonal && Livre(a, c, dados, rota, rebaixo))
                pontos.RemoveAt(i);
        }

        private bool Livre(Ponto a, Ponto c, ObstaculosDoTubo dados, Rota rota, double rebaixo, Ponto? borda = null,
            bool conferirRaio = false)
        {
            if (Horizontal(a, c) <= Epsilon || FaltaQueda(a, c, Prumada.DeclividadePercentual) || !dados.SobOTeto(a, c)) return false;
            var ate = borda ?? c;
            foreach (var o in dados.Todos)
            {
                if (o.PassaPorCima(c.Z) || a.Z <= o.EixoMaximoMm + Epsilon && ate.Z + rebaixo >= o.EixoMinimoMm - Epsilon) continue;
                if (o.Regiao.Cobre(a, o.SoPorBaixo ? ate : c, dados.AlcanceMm)) return false;
            }
            var paredes = dados.ParedesLeves(c.Z);
            var cruzadas = conferirRaio ? paredes.Where(p => p.Regiao.Cobre(a, c, dados.RaioMm)).Select(p => p.Referencia)
                : ObstaculosDoTubo.Cruzadas(paredes, a, c);
            if (cruzadas.Except(rota.ParedesAtravessadas).Any()) return false;
            return Cabe(a, a) && Cabe(c, ate);

            bool Cabe(Ponto ponto, Ponto noForro)
            {
                var forro = dados.EixoSobreOForro(noForro);
                var laje = dados.EixoSobALaje(ponto, dados.AlcanceMm);
                return forro.Origem != OrigemDaMedida.Ausente && laje.Origem != OrigemDaMedida.Ausente &&
                    noForro.Z + rebaixo >= forro.ValorMm - Epsilon && ponto.Z <= laje.ValorMm + Epsilon;
            }
        }

        private static bool FaltaQueda(Ponto a, Ponto b, double percentual)
        {
            // A busca arredonda a distância de cada passo a centésimos de milímetro antes de calcular a queda.
            double distancia = Horizontal(a, b);
            double erro = 0.005 * Math.Ceiling(distancia / AlturasDoPavimento.CelulaDaGradeMm);
            return a.Z - b.Z + Epsilon < (distancia - erro) * percentual / 100;
        }

        private static Ponto Somar(Ponto p, Ponto direcao, double mm) =>
            new Ponto(p.X + direcao.X * mm, p.Y + direcao.Y * mm, p.Z + direcao.Z * mm);

        private static Ponto Unitario(Ponto a, Ponto b) => Somar(default, Diferenca(b, a), 1 / Comprimento(a, b));

        private void Limpar()
        {
            _tracado.Clear();
            _raios.Clear();
            Curvas = 0;
        }

        // Raio de estudo no eixo. Cada curva ocupa R tan(ângulo/2) das duas retas vizinhas.
        private bool Arredondar(List<Ponto> vertices)
        {
            Limpar();
            double ocupado = 0;
            Acrescentar(vertices[0]);
            for (int i = 1; i + 1 < vertices.Count; i++)
            {
                Ponto a = vertices[i - 1], b = vertices[i], c = vertices[i + 1];
                Ponto u = Unitario(a, b), v = Unitario(b, c);
                double cos = Math.Min(1, Math.Max(-1, ProdutoEscalar(u, v)));
                double angulo = Math.Acos(cos);
                double recuo = RaioDaCurvaMm * Math.Tan(angulo / 2);
                if (ocupado + recuo > Comprimento(a, b) + Epsilon || recuo > Comprimento(b, c) + Epsilon) return false;
                ocupado = recuo;
                if (angulo < 1e-6) { Acrescentar(b); continue; }
                Curvas++;
                Ponto entrada = Somar(b, u, -recuo);
                Acrescentar(entrada);
                Ponto normal = Unitario(default, Somar(v, u, -cos));
                int partes = (int)Math.Ceiling(angulo / (Math.PI / 18));
                // Aumentar o raio pela flecha da corda cobre também o lado de fora do arco.
                double flecha = RaioDaCurvaMm * (1 - Math.Cos(angulo / (2 * partes)));
                for (int j = 1; j <= partes; j++)
                {
                    double t = j * angulo / partes;
                    Acrescentar(Somar(Somar(entrada, u, RaioDaCurvaMm * Math.Sin(t)),
                        normal, RaioDaCurvaMm * (1 - Math.Cos(t))), flecha);
                }
            }
            Acrescentar(vertices.Last());
            return true;
        }

        private void Acrescentar(Ponto ponto, double flecha = 0)
        {
            if (_tracado.Count > 0)
            {
                if (Comprimento(_tracado.Last(), ponto) <= Epsilon) return;
                _raios.Add(Prumada.DiametroExternoDoDesvioMm / 2 + flecha);
            }
            _tracado.Add(ponto);
        }

        internal bool AtingeVertical(TuboDaDescida tubo)
        {
            double raio = tubo.ExternoMm / 2;
            if (tubo.Centro.X < _minX - raio || tubo.Centro.X > _maxX + raio ||
                tubo.Centro.Y < _minY - raio || tubo.Centro.Y > _maxY + raio) return false;
            for (int i = 0; i < _raios.Count; i++)
            {
                var perto = ContornoImplantacao.Projetar(tubo.Centro, _tracado[i], _tracado[i + 1]);
                if (Horizontal(tubo.Centro, perto) < raio + Raio(i, true) - Epsilon) return true;
            }
            return false;
        }

        internal bool InterfereCom(EixoDoDesvio outro) => InterfereCom(outro, false);

        internal bool InterfereCom(EixoDoDesvio outro, bool comBolsas)
        {
            if (_maxX < outro._minX || _minX > outro._maxX || _maxY < outro._minY || _minY > outro._maxY)
                return false;
            for (int i = 0; i < _raios.Count; i++)
            for (int j = 0; j < outro._raios.Count; j++)
            {
                double limite = Raio(i, comBolsas) + outro.Raio(j, comBolsas) - Epsilon;
                if (InterferenciaSanitaria.DistanciaQuadrada(_tracado[i], _tracado[i + 1],
                    outro._tracado[j], outro._tracado[j + 1]) < limite * limite) return true;
            }
            return false;
        }

        // A corda pertence ao arco. Nas retas, o espaço das bolsas é conferido nas duas extremidades.
        internal bool NaCurva(int i) => _raios[i] > Prumada.DiametroExternoDoDesvioMm / 2;

        internal double Raio(int i, bool comBolsas) => comBolsas && NaCurva(i) ? Math.Max(_raios[i], _bolsa) : _raios[i];
    }
}
