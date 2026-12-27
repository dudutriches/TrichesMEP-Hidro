using System;
using System.Collections.Generic;
using TrichesMEP.Hidro.Core.Geometria;
using static TrichesMEP.Hidro.Core.ModelagemHidrossanitaria.ContornoImplantacao;

namespace TrichesMEP.Hidro.Core.Shafts
{
    /// <summary>Entre os centros de duas células vizinhas, só a quina de um obstáculo pode ficar mais perto do tubo do que fica dos
    /// dois. Aqui estão os passos que têm alguma a menos da folga e entre que cotas ela deixa o eixo.</summary>
    internal sealed class QuinasNoPasso
    {
        private readonly Dictionary<(int, int), (double MinimoMm, double MaximoMm)> _limites =
            new Dictionary<(int, int), (double MinimoMm, double MaximoMm)>();
        private readonly bool[] _temNaCelula; // quase nenhuma tem: poupa a consulta a cada passo da busca

        public QuinasNoPasso(GradeDeRotas grade)
        {
            _temNaCelula = new bool[grade.Celulas];
            double alcanceMm = grade.DoTubo.AlcanceMm;
            foreach (Obstaculo obstaculo in grade.DoTubo.Todos)
                foreach (Ponto quina in obstaculo.Regiao.Quinas)
                    foreach (int celula in grade.NaCaixa(new[] { quina }, alcanceMm + AlturasDoPavimento.CelulaDaGradeMm))
                        LimitarEmVolta(grade, obstaculo, quina, celula, alcanceMm);
        }

        internal bool TemNaCelula(int celula) => _temNaCelula[celula];

        /// <summary>Sem quina, os limites são infinitos.</summary>
        public (double MinimoMm, double MaximoMm) Limites(int celula, int vizinha) =>
            _temNaCelula[celula] && _limites.TryGetValue(Passo(celula, vizinha), out var limites)
                ? limites : (double.NegativeInfinity, double.PositiveInfinity);

        // Os passos que saem da célula e chegam a menos do alcance da quina.
        private void LimitarEmVolta(GradeDeRotas grade, Obstaculo obstaculo, Ponto quina, int celula, double alcanceMm)
        {
            if (!grade.Livre(celula)) return;
            for (int direcao = 0; direcao < GradeDeRotas.Direcoes; direcao++)
            {
                int vizinha = grade.LivreAoLado(celula, direcao);
                if (vizinha < celula) continue; // cada passo, uma vez
                if (obstaculo.PassaPorCima(Math.Max(grade.EixoMinimoMm(celula), grade.EixoMinimoMm(vizinha)))) continue;
                Ponto maisPerto = Projetar(quina, grade.Centro(celula), grade.Centro(vizinha));
                if (Medida.Horizontal(quina, maisPerto) < alcanceMm) Limitar(celula, vizinha, obstaculo);
            }
        }

        private void Limitar(int celula, int vizinha, Obstaculo obstaculo)
        {
            var (minimoMm, maximoMm) = Limites(celula, vizinha);
            _limites[Passo(celula, vizinha)] = (Math.Max(minimoMm, obstaculo.EixoMinimoMm), Math.Min(maximoMm, obstaculo.EixoMaximoMm));
            _temNaCelula[celula] = _temNaCelula[vizinha] = true;
        }

        private static (int, int) Passo(int a, int b) => a < b ? (a, b) : (b, a);
    }
}
