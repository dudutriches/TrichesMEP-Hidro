using System;
using System.Globalization;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.Infra;

namespace TrichesMEP.Hidro.Revit.FerramentasMep
{
    /// <summary>Tolerâncias de montagem e a tolerância angular do projeto (usada no Tê). O Conectar e o Conectar em cadeia
    /// usam o limite fixo EscolhaDePar.ToleranciaDoConectarGraus, como o plugin de referência.</summary>
    internal static class ToleranciaMep
    {
        internal const double PadraoGraus = 5;
        internal const double PosicaoPes = 0.1 / Medida.MmPorPe;
        internal const double OrientacaoRad = 1e-5;

        /// <summary>Lê PipeSettings.ConnectorTolerance ("Tolerância do conector" em Configurações mecânicas > Tubulação,
        /// 5° de fábrica): na API do Revit 2023 é a única tolerância angular de conexão da tubulação gravada no projeto
        /// (GetSpecificFittingAngles e FittingAngleUsage são ângulos de conexão, não tolerância). O valor vem na unidade
        /// interna de ângulo, radianos. Fora de (0°, 90°] ou sem leitura, usa 5°.</summary>
        internal static double Graus(Document d)
        {
            try
            {
                double graus = PipeSettings.GetPipeSettings(d).ConnectorTolerance * 180 / Math.PI;
                if (graus > 0 && graus <= 90)
                {
                    Log.Info("Tolerância angular " + graus.ToString("0.###", CultureInfo.InvariantCulture) +
                        "° lida de PipeSettings.ConnectorTolerance.");
                    return graus;
                }
                Log.Info("PipeSettings.ConnectorTolerance fora da faixa (" + graus.ToString(CultureInfo.InvariantCulture) +
                    "°); usando o padrão de 5°.");
            }
            catch (Exception ex)
            {
                Log.Erro("Não foi possível ler PipeSettings.ConnectorTolerance; usando o padrão de 5°.", ex);
            }
            return PadraoGraus;
        }
    }
}
