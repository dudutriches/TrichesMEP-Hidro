using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.Shafts
{
    // Na análise do pavimento inteiro, as mesmas células atendem a várias origens. O cache termina com o nível.
    internal sealed class GradesDaTransicao
    {
        private readonly PavimentoLido _piso;
        private readonly IReadOnlyList<RegiaoEmPlanta> _semTubo;
        private readonly double _curva;
        private readonly Dictionary<(double, double), GradeDeRotas> _grades = new Dictionary<(double, double), GradeDeRotas>();

        internal GradesDaTransicao(CaminhoDaDescida caminho, AlturasInformadas informadas, double curva)
        {
            _piso = caminho.Analisado.Pavimento;
            _semTubo = caminho.AreasSemTubo;
            _curva = curva;
            Alturas = new AlturasDoPavimento(_piso, informadas);
        }

        internal AlturasDoPavimento Alturas { get; }

        internal GradeDeRotas Obter(IReadOnlyList<Ponto> pontos, double diametro, double rebaixo)
        {
            // Uma origem distante pode recortar a grade de outra. Só reutiliza quando a cobertura inteira cabe no alcance.
            double alcance = GradeDeRotas.AlcanceDasPrumadasMm - PavimentoLido.ForroOuPisoProximoMm;
            bool inteira = _piso.CoberturaDoTeto.SelectMany(e => e.Regiao.Contorno).All(p =>
                Math.Abs(p.X - pontos[0].X) <= alcance && Math.Abs(p.Y - pontos[0].Y) <= alcance);
            if (inteira && _grades.TryGetValue((diametro, rebaixo), out var pronta)) return pronta;
            var grade = new GradeDeRotas(_piso, Alturas, _semTubo, pontos, diametro, _curva, rebaixo);
            if (inteira) _grades[(diametro, rebaixo)] = grade;
            return grade;
        }
    }
}
