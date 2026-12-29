using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Shafts;
using static TrichesMEP.Hidro.Core.Tests.Shafts.PredioEmTorre;

namespace TrichesMEP.Hidro.Core.Tests.Shafts
{
    /// <summary>Um prédio inteiro, sorteado com semente fixa: a mesma semente dá sempre a mesma cena. No tipo, dois a quatro
    /// banheiros numa fila, de costas dois a dois, e a cozinha com a área de serviço na outra. Embaixo, o tipo se repete ou muda,
    /// com vigas, pilares, lajes com e sem furo, forro, vaga, escada, porta, janela, elevador e shaft aprovado sorteados.</summary>
    internal sealed class PredioSorteado
    {
        private const double PeMm = 2850, FachadaNorteMm = 7850;
        private static readonly string[] Abaixo = { Tipo2, Primeiro, Terreo };

        private readonly Random _sorteio;
        private readonly List<string> _cena = new List<string>();
        private readonly List<Prisma> _paredes = new List<Prisma>(), _pilares = new List<Prisma>();
        private readonly List<PecaLida> _pecas = new List<PecaLida>();
        private readonly List<Ponto> _molhados = new List<Ponto>();
        private readonly List<(double X0, double X1, double Y1)> _banheiros = new List<(double, double, double)>();
        private int _id = 100;

        private PredioSorteado(int semente)
        {
            _sorteio = new Random(semente);
            Semente = semente;
            Banheiros();
            CozinhaEServico();
            Pilares();
            Torre = Padrao().So(Tipo3, Andar(Tipo3)).Com(Tipo3, _pecas.ToArray());
            bool repete = true;
            var abertos = new List<string>();
            foreach (string andar in Abaixo)
            {
                repete = repete && Vez(andar == Tipo2 ? 0.6 : 0.4);
                Torre = Torre.So(andar, repete ? Andar(andar) : Aberto(andar));
                if (repete) Torre = Torre.Com(andar, _pecas.ToArray());
                else abertos.Add(andar);
                _cena.Add($"{andar} {(repete ? "repete o tipo" : "aberto")}");
            }
            Vagas();
            Existentes = Aprovados().ToList();
            Esgoto = Vez(0.25) ? 2 : 1;
            Pluvial = U(0, 2);
            PeDireitoMm = 2400 + 50 * U(0, 5);
            _cena.Add($"{Esgoto} de esgoto e {Pluvial} de pluvial, forro a {PeDireitoMm} mm");
            Presos();
            // Por último: o resto da cena não muda quando uma peça nova entra no sorteio.
            foreach (string andar in abertos) VaosEEscada(andar);
            ElevadorAoLado();
        }

        /// <summary>Os prédios da suíte. De 1300 sorteados, são os que juntos acusam os erros plantados no cálculo.</summary>
        internal static readonly IReadOnlyList<int> Sementes =
            new[] { 4, 10, 11, 12, 14, 18, 22, 28, 30, 35, 45, 58, 68, 69, 72, 78, 84, 107, 113, 251, 57, 138, 243, 751 };

        internal static PredioSorteado Com(int semente) => new PredioSorteado(semente);

        internal int Semente { get; }
        internal PredioEmTorre Torre { get; private set; }
        /// <summary>O que o gerador pôs no tipo. Tanque e lavadora no mesmo cômodo são um serviço só.</summary>
        internal List<(TipoDeAparelho Tipo, Ponto Centro)> Aparelhos { get; private set; } = new List<(TipoDeAparelho, Ponto)>();
        /// <summary>Shafts do projetista, sem dono anotado, em cada pavimento abaixo do tipo.</summary>
        internal IReadOnlyList<(int Nivel, ShaftExistente Shaft)> Existentes { get; private set; }
        internal int Esgoto { get; }
        internal int Pluvial { get; }
        internal double PeDireitoMm { get; }
        /// <summary>O que repete a cena: a semente, o que ela sorteou e o que mudou depois.</summary>
        internal string Cena => $"semente {Semente}: {string.Join("; ", _cena)}{_nota}";

        internal PredioSorteado Girado(double graus) => Movido(p => PredioEmTorre.Girado(p, graus, default), $"girado {graus}°");
        internal PredioSorteado Espelhado() => Movido(p => new Ponto(-p.X, p.Y, 0), "espelhado");
        internal PredioSorteado Embaralhado(int semente) => Copia(c => c.Torre = Torre.Embaralhado(semente), "em outra ordem de leitura");

        /// <summary>A arquitetura saiu do lugar e a estrutura ficou. Os aparelhos vão com ela.</summary>
        internal PredioSorteado ComArquiteturaMovida(double mm)
        {
            Ponto Mover(Ponto p) => new Ponto(p.X + mm * 0.6, p.Y + mm * 0.8, 0);
            return Copia(c =>
            {
                c.Torre = Torre.Movido(Mover, e => e.Categoria is CategoriaDoPrisma.ParedeLeve or CategoriaDoPrisma.PortaOuJanela);
                c.Aparelhos = Aparelhos.Select(a => (a.Tipo, Mover(a.Centro))).ToList();
            }, $"arquitetura {mm} mm fora do lugar");
        }

        /// <summary>A mesma peça lida outra vez, a 100 mm da primeira.</summary>
        internal PredioSorteado ComPecaAMais()
        {
            var c = Aparelhos[0].Centro;
            return Copia(p => p.Torre = Torre.Com(Tipo3, Chuveiro(new Ponto(c.X, c.Y + 100, 0))), "com o Chuveiro repetido ao lado");
        }

        private PredioSorteado Movido(Func<Ponto, Ponto> mover, string nota) => Copia(c =>
        {
            c.Torre = Torre.Movido(mover);
            c.Aparelhos = Aparelhos.Select(a => (a.Tipo, mover(a.Centro))).ToList();
            c.Existentes = Existentes.Select(e => (e.Nivel, new ShaftExistente(e.Shaft.Codigo, e.Shaft.Situacao,
                e.Shaft.Retangulo.Select(mover).ToList()))).ToList();
        }, nota);

        private PredioSorteado Copia(Action<PredioSorteado> mudar, string nota)
        {
            var copia = (PredioSorteado)MemberwiseClone();
            mudar(copia);
            copia._nota = _nota + ", " + nota;
            return copia;
        }

        private string _nota = "";

        private int U(int de, int ate) => _sorteio.Next(de, ate + 1);
        private bool Vez(double chance) => _sorteio.NextDouble() < chance;
        private Prisma E(CategoriaDoPrisma categoria, double x0, double y0, double x1, double y1, double fundo = 0, double topo = PeMm) =>
            Elemento(categoria, _id++, x0, y0, x1, y1, fundo, topo);
        private void Parede(double x0, double y0, double x1, double y1) => _paredes.Add(E(CategoriaDoPrisma.ParedeLeve, x0, y0, x1, y1));
        private void Vao(double x0, double y0, double x1, double y1, double fundo = 0) =>
            _paredes.Add(E(CategoriaDoPrisma.PortaOuJanela, x0, y0, x1, y1, fundo, 2100));
        private PecaLida Chuveiro(Ponto c) => Peca(TipoDePeca.Chuveiro, c.X - 100, c.Y - 100, c.X + 100, c.Y + 100, _id++);

        private void Banheiros()
        {
            int quantos = U(2, 4), fechados = 0;
            double x = U(0, 3) * 100, inicio = x, fundo = 150 + U(20, 26) * 100, divisa = U(2, 3) * 50;
            for (int i = 0; i < quantos; i++)
            {
                double largura = U(15, 21) * 100, x0 = x + divisa, x1 = x0 + largura;
                bool aLeste = i % 2 == 0; // o par fica de costas, com a parede entre os dois chuveiros
                double Do(double daParedeMolhada) => aLeste ? x1 - daParedeMolhada : x0 + daParedeMolhada;
                Parede(x, 150, x0, fundo);
                Vao(Math.Min(Do(largura - 100), Do(largura - 800)), fundo, Math.Max(Do(largura - 100), Do(largura - 800)), fundo + 150);
                var chuveiro = new Ponto(Do(U(12, 30) * 10), 150 + U(12, 60) * 10, 0);
                _pecas.Add(Chuveiro(chuveiro));
                _banheiros.Add((x, x1 + divisa, fundo + 150));
                Aparelhos.Add((TipoDeAparelho.Chuveiro, chuveiro));
                _molhados.Add(chuveiro);
                PecaNoCanto(TipoDePeca.Lavatorio, Do(0), Do(450), fundo - 500, fundo);
                PecaNoCanto(TipoDePeca.Bacia, Do(largura - 600), Do(largura), 900, 1300);
                if (Vez(0.25)) // o shaft que a arquitetura já fechou, no canto seco
                {
                    fechados++;
                    double canto = Do(largura), quina = Do(largura - 500), fora = Do(largura - 600);
                    Parede(Math.Min(quina, fora), 150, Math.Max(quina, fora), 450);
                    Parede(Math.Min(canto, quina), 350, Math.Max(canto, quina), 450);
                }
                else if (Vez(0.3)) Vao(Do(largura / 2) - 300, 0, Do(largura / 2) + 300, 150, 1500);
                x = x1;
            }
            Parede(x, 150, x + divisa, fundo);
            Parede(inicio, 0, x + divisa, 150);
            Parede(inicio, fundo, x + divisa, fundo + 150);
            _cena.Add($"{quantos} banheiros com divisa de {divisa} mm e {fechados} shafts fechados");
        }

        private void PecaNoCanto(TipoDePeca tipo, double x0, double x1, double y0, double y1) =>
            _pecas.Add(Peca(tipo, Math.Min(x0, x1), y0, Math.Max(x0, x1), y1, _id++));

        private void CozinhaEServico()
        {
            double x0 = U(1, 20) * 100, divisa = x0 + U(24, 32) * 100, x1 = divisa + 150 + U(15, 22) * 100, sul = 5000;
            Parede(x0 - 100, sul, x1 + 150, sul + 150);
            Parede(x0 - 100, FachadaNorteMm, x1 + 150, 8000);
            Parede(x0 - 100, sul + 150, x0, FachadaNorteMm);
            Parede(divisa, sul + 150, divisa + 150, FachadaNorteMm);
            Parede(x1, sul + 150, x1 + 150, FachadaNorteMm);
            Vao(x0 + 100, sul, x0 + 900, sul + 150);
            Vao(x1 - 800, sul, x1 - 100, sul + 150);
            double pia = x0 + U(5, 12) * 100;
            _pecas.Add(Peca(TipoDePeca.Bancada, x0, FachadaNorteMm - 600, divisa - 700, FachadaNorteMm, _id++));
            _pecas.Add(Peca(TipoDePeca.Pia, pia - 250, FachadaNorteMm - 500, pia + 250, FachadaNorteMm - 100, _id++));
            Aparelhos.Add((TipoDeAparelho.Pia, new Ponto(pia, FachadaNorteMm - 300, 0)));
            _pecas.Add(Peca(TipoDePeca.Tanque, divisa + 200, FachadaNorteMm - 580, divisa + 700, FachadaNorteMm - 80, _id++));
            var tanque = new Ponto(divisa + 450, FachadaNorteMm - 330, 0);
            Aparelhos.Add((TipoDeAparelho.Servico, tanque));
            bool naCozinha = Vez(0.4);
            double lavadora = naCozinha ? divisa - 640 : divisa + 750;
            _pecas.Add(Peca(TipoDePeca.Lavadora, lavadora, FachadaNorteMm - 620, lavadora + 600, FachadaNorteMm - 20, _id++));
            if (naCozinha) Aparelhos.Add((TipoDeAparelho.Servico, new Ponto(lavadora + 300, FachadaNorteMm - 320, 0)));
            _molhados.Add(new Ponto(pia, FachadaNorteMm - 300, 0));
            _molhados.Add(tanque);
            _cena.Add("cozinha e serviço" + (naCozinha ? ", com a lavadora do lado da cozinha" : ""));
        }

        // A mesma prumada de pilares em todos os andares, no corredor entre as duas filas.
        private void Pilares()
        {
            for (int i = 0, n = U(2, 4); i < n; i++)
            {
                double x = U(0, 95) * 100, y = U(0, 1) == 0 ? 3100 : 4500;
                _pilares.Add(E(CategoriaDoPrisma.Pilar, x, y, x + U(2, 5) * 100, y + U(2, 4) * 100));
            }
            if (!Vez(0.4)) return;
            double e = U(10, 70) * 100;
            foreach (var (x0, y0, x1, y1) in new[]
                { (e, 3400.0, e + 1800, 3550.0), (e, 3550.0, e + 150, 4500.0), (e + 1650, 3550.0, e + 1800, 4500.0) })
                _pilares.Add(E(CategoriaDoPrisma.ParedeEstrutural, x0, y0, x1, y1));
            _elevador = Regiao(e, 3400, e + 1800, 4500);
            _cena.Add("elevador");
        }

        private RegiaoEmPlanta _elevador;

        private Prisma[] Andar(string andar) => _paredes.Concat(_pilares).Concat(Estrutura(andar)).ToArray();

        private Prisma[] Aberto(string andar)
        {
            var paredes = Enumerable.Range(0, U(2, 5)).Select(_ => Faixa(CategoriaDoPrisma.ParedeLeve, U(9, 15) * 10, 0, PeMm)).ToList();
            // As duas fachadas continuam até embaixo.
            paredes.Add(E(CategoriaDoPrisma.ParedeLeve, 0, 0, 10000, 150));
            paredes.Add(E(CategoriaDoPrisma.ParedeLeve, 0, FachadaNorteMm, 10000, 8000));
            return paredes.Concat(_pilares).Concat(Estrutura(andar)).ToArray();
        }

        private IEnumerable<Prisma> Estrutura(string andar)
        {
            int laje = U(0, 2);
            yield return laje == 0 ? Laje() : laje == 1 ? Laje(Nervuras()) : Laje(Aberturas());
            if (laje > 0) _cena.Add($"laje de {andar} {(laje == 1 ? "nervurada" : "com aberturas")}");
            for (int i = 0, n = U(0, 2); i < n; i++) yield return Faixa(CategoriaDoPrisma.Viga, U(14, 20) * 10, -50 * U(6, 12), 0);
            // As vigas que param a prumada: raras sob o tipo, comuns embaixo.
            foreach (var p in _molhados.Where(_ => Vez(andar == Tipo3 ? 0.12 : andar == Tipo2 ? 0.4 : 0.3)).ToList())
                yield return E(CategoriaDoPrisma.Viga, Math.Max(0, p.X - U(4, 12) * 100), Math.Max(0, p.Y - U(3, 8) * 100),
                    p.X + U(4, 12) * 100, Math.Min(8000, p.Y + U(3, 8) * 100), -500, 0);
            if (andar != Tipo3 && Vez(0.4))
                yield return E(CategoriaDoPrisma.Forro, 0, 0, 10000, 8000, 2400 + 50 * U(0, 4), 2620);
        }

        private Prisma Faixa(CategoriaDoPrisma categoria, double espessura, double fundo, double topo)
        {
            double comprimento = U(12, 60) * 100, x = U(0, 90) * 100, y = U(5, 70) * 100;
            return U(0, 1) == 0
                ? E(categoria, Math.Max(0, x - comprimento / 2), y, Math.Min(10000, x + comprimento / 2), y + espessura, fundo, topo)
                : E(categoria, x, Math.Max(0, y - comprimento / 2), x + espessura, Math.Min(8000, y + comprimento / 2), fundo, topo);
        }

        private static Ponto[][] Nervuras() => (from x in Enumerable.Range(0, 16) from y in Enumerable.Range(0, 12)
            select PredioFicticio.Retangulo(100 + 610 * x, 200 + 610 * y, 580 + 610 * x, 680 + 610 * y)).ToArray();

        private Ponto[][] Aberturas() => _molhados
            .Select(p => (X: p.X + U(-6, 3) * 50, Y: Math.Max(50, Math.Min(7550, p.Y + U(-6, 3) * 50))))
            .Where((_, i) => i % 2 == 0).Select(p => PredioFicticio.Retangulo(p.X, p.Y, p.X + 500, p.Y + 300)).ToArray();

        private void Vagas()
        {
            if (_elevador != null) Torre = Torre.ComAreaSemTubo(_elevador);
            double x = U(0, 70) * 100;
            if (Vez(0.6)) Torre = Torre.ComVaga(Terreo, Regiao(x, 2900, x + 2500, 7900));
            if (Vez(0.3)) Torre = Torre.ComAreaSemShaft(Primeiro, Regiao(x, 200, x + 1500, 1800));
        }

        // No andar aberto, a porta ou a janela na fachada e a escada caem perto de onde a prumada desce.
        private void VaosEEscada(string andar)
        {
            if (Vez(0.5))
            {
                var p = _molhados[U(0, _molhados.Count - 1)];
                bool porta = Vez(0.5);
                double x = Math.Max(0, p.X + U(-12, 4) * 100), y = p.Y < 4000 ? 0 : FachadaNorteMm;
                Torre = Torre.Com(andar, E(CategoriaDoPrisma.PortaOuJanela, x, y, x + U(8, 16) * 100, y + 150, porta ? 0 : 1000, 2100));
                _cena.Add($"{(porta ? "porta" : "janela")} em {andar}");
            }
            if (!Vez(0.3)) return;
            var c = _molhados[U(0, _molhados.Count - 1)];
            double oeste = Math.Max(0, c.X + U(-15, 5) * 100), sul = Math.Max(150, Math.Min(4850, c.Y + U(-15, 5) * 100));
            Torre = Torre.Com(andar, E(CategoriaDoPrisma.Escada, oeste, sul, oeste + 1200, sul + 3000));
            _cena.Add($"escada em {andar}");
        }

        // Em alvenaria, que não para o tubo: só a área marcada diz que ali não passa.
        private void ElevadorAoLado()
        {
            double x = _banheiros[_banheiros.Count - 1].X1;
            if (_elevador != null || x > 8200 || !Vez(0.5)) return;
            var paredes = new[] { (x, 150.0, x + 150, 1650.0), (x + 1650, 150.0, x + 1800, 1650.0), (x + 150, 150.0, x + 1650, 300.0) }
                .Select(p => E(CategoriaDoPrisma.ParedeLeve, p.Item1, p.Item2, p.Item3, p.Item4)).ToArray();
            Torre = Abaixo.Prepend(Tipo3).Aggregate(Torre, (torre, andar) => torre.Com(andar, paredes))
                .ComAreaSemTubo(Regiao(x, 150, x + 1800, 1650));
            _cena.Add("elevador ao lado do último banheiro");
        }

        // O banheiro que não desce em canto nenhum, para a busca, e a cozinha em que nenhum shaft cabe.
        private void Presos()
        {
            if (Vez(0.4))
            {
                int n = U(0, _banheiros.Count - 1);
                var (x0, x1, y1) = _banheiros[n];
                Torre = Torre.Com(Tipo3, E(CategoriaDoPrisma.Viga, x0, 0, x1, y1, -500, 0));
                _cena.Add($"banheiro {n + 1} todo sobre viga");
            }
            if (!Vez(0.15)) return;
            Torre = Torre.ComAreaSemShaft(Tipo3, Regiao(0, 4500, 10000, 8000));
            _cena.Add("cozinha em área sem shaft");
        }

        private IEnumerable<(int, ShaftExistente)> Aprovados()
        {
            for (int nivel = 0; nivel < Abaixo.Length; nivel++)
            {
                if (!Vez(0.25)) continue;
                var p = _molhados[U(0, _molhados.Count - 1)];
                double x = Math.Max(0, p.X + U(-10, 4) * 100), y = p.Y < 4000 ? 150 : FachadaNorteMm - 150;
                _cena.Add($"shaft {(nivel == 1 ? "sugerido" : "aprovado")} em {Abaixo[nivel]}");
                yield return (nivel, new ShaftExistente($"EX-{nivel + 1}", nivel == 1 ? SituacaoDoShaft.Sugerido : SituacaoDoShaft.Aprovado,
                    PredioFicticio.Retangulo(x, y, x + 600, y + 150)));
            }
        }
    }
}
