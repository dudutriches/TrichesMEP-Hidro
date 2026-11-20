using System;
using System.Globalization;
using System.Linq;
using System.Text;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Core.Diagnostico
{
    public static class RelatorioDiagnostico
    {
        public static string ParaCsv(ResultadoDiagnostico resultado)
        {
            if (resultado == null) throw new ArgumentNullException(nameof(resultado));
            var csv = new StringBuilder();
            csv.AppendLine("Situação;ID;Categoria;Tipo;Sistema;DN (mm);Comprimento do eixo (mm);Z inicial (mm);Z final (mm);Desnível absoluto (mm);Declividade geométrica absoluta (%);Pontas abertas;Observações;Avisos");
            string situacao = resultado.Parcial ? "Parcial" : "Completa";
            string avisos = Texto(string.Join(" | ", resultado.Avisos));
            bool primeiraLinha = true;
            foreach (var no in resultado.Componentes.OrderBy(c => c.Id))
            {
                string[] campos = { situacao, no.Id.ToString(CultureInfo.InvariantCulture), Texto(no.Categoria), Texto(no.Tipo), Texto(no.Sistema),
                    Numero(no.DiametroMm), Numero(no.ComprimentoMm), Numero(no.CotaInicialMm), Numero(no.CotaFinalMm),
                    Numero(no.DesnivelMm), Numero(no.DeclividadePercentual),
                    no.PontasAbertas >= 0 ? no.PontasAbertas.Value.ToString(CultureInfo.InvariantCulture) : "", Texto(no.Observacao), primeiraLinha ? avisos : "" };
                csv.AppendLine(string.Join(";", campos.Select(Escapar)));
                primeiraLinha = false;
            }
            if (resultado.Componentes.Count == 0)
                csv.AppendLine(string.Join(";", new[] { situacao, "", "", "", "", "", "", "", "", "", "", "", "", avisos }.Select(Escapar)));
            return csv.ToString();
        }

        // O separador ";" e o BOM são os do Excel em português, e os decimais também: com ponto, ele lê "12.5" como data.
        private static readonly CultureInfo Excel = CultureInfo.GetCultureInfo("pt-BR");

        private static string Numero(double? valor) => Medida.Finito(valor)
            ? valor.Value.ToString("G", Excel) : "";

        // Planilhas podem interpretar texto como fórmula, mesmo com espaços/controles iniciais.
        // Números passam somente por Numero e preservam o sinal da coordenada.
        private static string Texto(string valor)
        {
            if (string.IsNullOrEmpty(valor)) return valor;
            foreach (char caractere in valor)
            {
                if (caractere == '\t' || caractere == '\r' || caractere == '\n') return "'" + valor;
                if (!char.IsWhiteSpace(caractere)) return "=+-@".IndexOf(caractere) >= 0 ? "'" + valor : valor;
            }
            return valor;
        }
        private static string Escapar(string valor)
        {
            valor = valor ?? "";
            return valor.IndexOfAny(new[] { ';', '"', '\r', '\n' }) >= 0 ? "\"" + valor.Replace("\"", "\"\"") + "\"" : valor;
        }
    }
}
