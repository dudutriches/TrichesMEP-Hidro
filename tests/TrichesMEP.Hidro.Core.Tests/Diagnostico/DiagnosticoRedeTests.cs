using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using TrichesMEP.Hidro.Core.Diagnostico;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.Diagnostico
{
    public class DiagnosticoRedeTests
    {
        private static ComponenteRede No(int id, double? comprimento = null, params int[] vizinhos) =>
            new ComponenteRede { Id = id, Categoria = "Tubos", Tipo = "Rígido", ComprimentoMm = comprimento,
                PontasAbertas = 0, Vizinhos = vizinhos };

        private static ResultadoDiagnostico Analisar(int[] sementes, params ComponenteRede[] nos)
        {
            var mapa = nos.ToDictionary(n => n.Id);
            return AnalisadorRede.Analisar(sementes, id => mapa.TryGetValue(id, out var no) ? no : null);
        }

        [Fact]
        public void Cadeia_soma_cada_tubo_uma_vez_e_pontas_conhecidas()
        {
            var a = No(1, 100, 2); a.PontasAbertas = 1;
            var b = No(2, 200, 1, 3);
            var c = No(3, 300, 2); c.PontasAbertas = 1;
            var r = Analisar(new[] { 1 }, a, b, c);
            Assert.Equal(new[] { 1, 2, 3 }, r.Componentes.Select(n => n.Id));
            Assert.Equal(600, r.ComprimentoTotalMm);
            Assert.Equal(2, r.PontasAbertasConhecidas);
            Assert.False(r.Parcial);
            Assert.Empty(r.Avisos);
        }

        [Fact]
        public void Ramificacao_percorre_todos_os_ramos_sem_somar_conexao()
        {
            var r = Analisar(new[] { 1 }, No(1, 100, 2), No(2, null, 4, 1, 3), No(3, 200, 2), No(4, 300, 2));
            Assert.Equal(new[] { 1, 2, 3, 4 }, r.Componentes.Select(n => n.Id));
            Assert.Equal(600, r.ComprimentoTotalMm);
        }

        [Fact]
        public void Ciclo_sementes_e_referencias_repetidas_nao_duplicam_leitura()
        {
            var mapa = new[] { No(1, 100, 2, 2, 3, 1), No(2, 200, 1, 3), No(3, 300, 2, 1) }.ToDictionary(n => n.Id);
            var lidos = new List<int>();
            var r = AnalisadorRede.Analisar(new[] { 3, 1, 3, 1 }, id => { lidos.Add(id); return mapa[id]; });
            Assert.Equal(new[] { 1, 3 }, r.Inicios);
            Assert.Equal(3, lidos.Count);
            Assert.Equal(3, lidos.Distinct().Count());
            Assert.Equal(600, r.ComprimentoTotalMm);
        }

        [Fact]
        public void Redes_separadas_so_entram_quando_semeadas()
        {
            var r = Analisar(new[] { 4, 1 }, No(1, 100, 2), No(2, 200, 1), No(4, 400), No(9, 900));
            Assert.Equal(new[] { 1, 2, 4 }, r.Componentes.Select(n => n.Id));
            Assert.Equal(700, r.ComprimentoTotalMm);
        }

        [Fact]
        public void Ordem_de_leitura_e_resultado_independe_da_ordem_de_entrada()
        {
            var mapa = new[] { No(1, null, 4, 2, 3, 2), No(2), No(3), No(4), No(9) }.ToDictionary(n => n.Id);
            var lidos = new List<int>();
            var r = AnalisadorRede.Analisar(new[] { 9, 1, 9 }, id => { lidos.Add(id); return mapa[id]; });
            Assert.Equal(new[] { 1, 9, 2, 3, 4 }, lidos);
            Assert.Equal(new[] { 1, 2, 3, 4, 9 }, r.Componentes.Select(n => n.Id));
        }

        [Fact]
        public void No_ausente_deixa_parcial_com_aviso_identificado()
        {
            var r = Analisar(new[] { 1 }, No(1, 100, 2));
            Assert.True(r.Parcial);
            Assert.False(r.LimiteExcedido);
            Assert.Single(r.Componentes);
            Assert.Contains(r.Avisos, a => a.Contains("2"));
        }

        [Fact]
        public void Id_inconsistente_nao_entra_no_resultado_nem_atravessa_vizinhos()
        {
            var lidos = new List<int>();
            var r = AnalisadorRede.Analisar(new[] { 1 }, id => { lidos.Add(id); return No(7, 10, 8); });
            Assert.True(r.Parcial);
            Assert.Empty(r.Componentes);
            Assert.Equal(new[] { 1 }, lidos);
            Assert.NotEmpty(r.Avisos);
        }

        [Fact]
        public void Leitura_incompleta_mantem_dados_e_nao_inventa_pontas()
        {
            var n = No(1, 100); n.LeituraIncompleta = true; n.PontasAbertas = null; n.Observacao = "Conector ilegível";
            var r = Analisar(new[] { 1 }, n);
            Assert.True(r.Parcial);
            Assert.Equal(100, r.ComprimentoTotalMm);
            Assert.Equal(0, r.PontasAbertasConhecidas);
            Assert.Null(r.Componentes[0].PontasAbertas);
            Assert.NotEmpty(r.Avisos);
        }

        [Fact]
        public void Terminal_com_pontas_nao_avaliadas_nao_faz_resultado_parcial()
        {
            var n = No(1); n.PontasAbertas = null; n.Observacao = "Limite de escopo";
            Assert.False(Analisar(new[] { 1 }, n).Parcial);
        }

        [Fact]
        public void Limite_interrompe_antes_da_terceira_leitura_e_marca_parcial()
        {
            var lidos = new List<int>();
            var r = AnalisadorRede.Analisar(new[] { 1 }, id => { lidos.Add(id); return No(id, 100, id + 1); }, 2);
            Assert.Equal(new[] { 1, 2 }, lidos);
            Assert.Equal(2, r.Componentes.Count);
            Assert.Equal(200, r.ComprimentoTotalMm);
            Assert.True(r.LimiteExcedido);
            Assert.True(r.Parcial);
            Assert.NotEmpty(r.Avisos);
        }

        [Fact]
        public void Rede_exatamente_no_limite_nao_gera_aviso_falso()
        {
            var r = AnalisadorRede.Analisar(new[] { 1, 2 }, id => No(id, 100, 1, 2), 2);
            Assert.False(r.LimiteExcedido);
            Assert.False(r.Parcial);
            Assert.Equal(200, r.ComprimentoTotalMm);
        }

        [Fact]
        public void Cancelamento_descarta_resultado_e_impede_proxima_leitura()
        {
            using (var cancelamento = new CancellationTokenSource())
            {
                var lidos = new List<int>();
                Assert.Throws<OperationCanceledException>(() => AnalisadorRede.Analisar(new[] { 1 }, id =>
                { lidos.Add(id); cancelamento.Cancel(); return No(id, 10, 2); }, cancelamento: cancelamento.Token));
                Assert.Equal(new[] { 1 }, lidos);
            }
        }

        [Fact]
        public void Cancelamento_previo_nao_consulta_leitor()
        {
            Assert.Throws<OperationCanceledException>(() => AnalisadorRede.Analisar(new[] { 1 },
                id => throw new Exception("Não deveria ler"), cancelamento: new CancellationToken(true)));
        }

        [Fact]
        public void Erro_global_do_leitor_nao_vira_resultado_parcial_silencioso()
        {
            Assert.Throws<InvalidOperationException>(() => AnalisadorRede.Analisar(new[] { 1 },
                id => throw new InvalidOperationException("API indisponível")));
        }

        [Fact]
        public void Fronteira_rejeita_argumentos_invalidos()
        {
            Assert.Throws<ArgumentNullException>(() => AnalisadorRede.Analisar(null, id => No(id)));
            Assert.Throws<ArgumentNullException>(() => AnalisadorRede.Analisar(new[] { 1 }, null));
            Assert.Throws<ArgumentOutOfRangeException>(() => AnalisadorRede.Analisar(new[] { 1 }, id => No(id), 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => AnalisadorRede.Analisar(new[] { -1 }, id => No(id)));
        }

        [Fact]
        public void Sementes_vazias_resultam_em_rede_vazia_completa()
        {
            var r = Analisar(new int[0]);
            Assert.Empty(r.Inicios); Assert.Empty(r.Componentes); Assert.False(r.Parcial);
            Assert.Equal(0, r.ComprimentoTotalMm);
        }

        [Theory]
        [InlineData(0, 20, 1000, 20, 2)]
        [InlineData(20, 0, 1000, 20, 2)]
        [InlineData(20, 20, 1000, 0, 0)]
        public void Geometria_reta_deriva_desnivel_e_percentual_absolutos(double z1, double z2, double xy, double dz, double percentual)
        {
            var n = No(1); n.CotaInicialMm = z1; n.CotaFinalMm = z2; n.ProjecaoHorizontalMm = xy;
            Assert.Equal(dz, n.DesnivelMm.Value, 8);
            Assert.Equal(percentual, n.DeclividadePercentual.Value, 8);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(0.001)]
        [InlineData(-1)]
        public void Vertical_quase_vertical_ou_projecao_invalida_nao_inventa_zero(double xy)
        {
            var n = No(1); n.CotaInicialMm = 0; n.CotaFinalMm = 20; n.ProjecaoHorizontalMm = xy;
            Assert.Null(n.DeclividadePercentual);
        }

        [Fact]
        public void Curva_ou_cota_ausente_nao_tem_percentual()
        {
            var n = No(1); n.CotaInicialMm = 0; n.CotaFinalMm = 20;
            Assert.Equal(20, n.DesnivelMm);
            Assert.Null(n.DeclividadePercentual);
            n.CotaFinalMm = null; n.ProjecaoHorizontalMm = 1000;
            Assert.Null(n.DesnivelMm); Assert.Null(n.DeclividadePercentual);
        }

        [Theory]
        [InlineData(double.NaN)]
        [InlineData(double.PositiveInfinity)]
        [InlineData(double.NegativeInfinity)]
        public void Dados_nao_finitos_nao_geram_derivados_e_tornam_resultado_parcial(double valor)
        {
            var n = No(1, valor); n.CotaInicialMm = valor; n.CotaFinalMm = 20; n.ProjecaoHorizontalMm = 1000;
            Assert.Null(n.DesnivelMm); Assert.Null(n.DeclividadePercentual);
            var r = Analisar(new[] { 1 }, n);
            Assert.True(r.Parcial); Assert.Equal(0, r.ComprimentoTotalMm); Assert.NotEmpty(r.Avisos);
            n.CotaInicialMm = 0; n.ProjecaoHorizontalMm = valor;
            Assert.Null(n.DeclividadePercentual);
        }

        [Fact]
        public void Overflow_geometrico_nao_produz_infinito()
        {
            var n = No(1); n.CotaInicialMm = -double.MaxValue; n.CotaFinalMm = double.MaxValue; n.ProjecaoHorizontalMm = 1;
            Assert.Null(n.DesnivelMm); Assert.Null(n.DeclividadePercentual);
            n.CotaInicialMm = 0; n.CotaFinalMm = double.MaxValue; n.ProjecaoHorizontalMm = 0.01;
            Assert.Null(n.DeclividadePercentual);
        }

        [Fact]
        public void Comprimento_negativo_e_pontas_negativas_nao_entram_nos_totais()
        {
            var n = No(1, -10); n.PontasAbertas = -1;
            var r = Analisar(new[] { 1 }, n);
            Assert.True(r.Parcial); Assert.Equal(0, r.ComprimentoTotalMm); Assert.Equal(0, r.PontasAbertasConhecidas);
        }

        [Fact]
        public void Vizinho_invalido_e_lista_ausente_sao_parciais()
        {
            var n = No(1, 100, -1);
            Assert.True(Analisar(new[] { 1 }, n).Parcial);
            n.Vizinhos = null;
            Assert.True(Analisar(new[] { 1 }, n).Parcial);
        }

        [Fact]
        public void Csv_escapa_campos_preserva_unidades_e_usa_a_virgula_decimal_do_excel_em_portugues()
        {
            var n = No(1, 12.5); n.Tipo = "Tê; \"especial\"\r\nlinha"; n.DiametroMm = 25.4;
            n.CotaInicialMm = 0; n.CotaFinalMm = 20; n.ProjecaoHorizontalMm = 1000;
            var anterior = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
                var csv = RelatorioDiagnostico.ParaCsv(Analisar(new[] { 1 }, n));
                Assert.Contains("\"Tê; \"\"especial\"\"\r\nlinha\"", csv);
                Assert.Contains("25,4", csv); Assert.Contains("12,5", csv);
                Assert.Contains("mm", csv); Assert.Contains("%", csv);
                Assert.Contains("Completa", csv);
                Assert.DoesNotContain("25.4", csv);
            }
            finally { CultureInfo.CurrentCulture = anterior; }
        }

        [Fact]
        public void Csv_identifica_parcial_e_preserva_pontas_indeterminadas_vazias()
        {
            var n = No(1); n.PontasAbertas = null; n.LeituraIncompleta = true; n.Observacao = "Leitura; parcial";
            var csv = RelatorioDiagnostico.ParaCsv(Analisar(new[] { 1 }, n));
            Assert.Contains("Parcial", csv); Assert.Contains("\"Leitura; parcial\"", csv);
            Assert.DoesNotContain("NaN", csv); Assert.DoesNotContain("Infinity", csv);
            Assert.Throws<ArgumentNullException>(() => RelatorioDiagnostico.ParaCsv(null));
        }
        [Fact]
        public void Csv_avisos_globais_aparecem_uma_vez_e_crescem_linearmente()
        {
            string Gerar(int quantidade)
            {
                var nos = Enumerable.Range(1, quantidade).Select(id => No(id)).ToArray();
                foreach (var no in nos) no.Observacao = "Observação individual " + no.Id;
                var r = new ResultadoDiagnostico { Componentes = nos, Parcial = true,
                    Avisos = Enumerable.Range(1, quantidade).Select(id => "G" + id + ":").ToArray() };
                return RelatorioDiagnostico.ParaCsv(r);
            }
            var mil = Gerar(1000);
            var doisMil = Gerar(2000);
            Assert.InRange(doisMil.Length, mil.Length, mil.Length * 3);
            Assert.InRange(doisMil.Length, 1, 1000000);
            Assert.Equal(1, doisMil.Split(new[] { "G1999:" }, StringSplitOptions.None).Length - 1);
            Assert.Contains("Observação individual 1999", doisMil);
            var linhas = doisMil.Split(new[] { Environment.NewLine }, StringSplitOptions.RemoveEmptyEntries);
            Assert.Equal(2001, linhas.Length);
            Assert.All(linhas, linha => Assert.Equal(14, linha.Split(';').Length));
        }

        [Fact]
        public void Csv_sem_componentes_tem_as_colunas_do_cabecalho_com_situacao_e_avisos()
        {
            var csv = RelatorioDiagnostico.ParaCsv(new ResultadoDiagnostico { Parcial = true, Avisos = new[] { "A1", "A2" } });
            var linhas = csv.Split(new[] { Environment.NewLine }, StringSplitOptions.RemoveEmptyEntries);
            Assert.Equal(2, linhas.Length);
            var colunas = linhas[1].Split(';');
            Assert.Equal(linhas[0].Split(';').Length, colunas.Length);
            Assert.Equal("Parcial", colunas[0]);
            Assert.Equal("A1 | A2", colunas[colunas.Length - 1]);
        }

        [Theory]
        [InlineData("=1+1", "'=1+1")]
        [InlineData("+1+1", "'+1+1")]
        [InlineData("-1+1", "'-1+1")]
        [InlineData("@SUM(A1)", "'@SUM(A1)")]
        [InlineData("\t=1+1", "'\t=1+1")]
        [InlineData("\r=1+1", "\"'\r=1+1\"")]
        [InlineData("\n=1+1", "\"'\n=1+1\"")]
        [InlineData(" =1+1", "' =1+1")]
        [InlineData(" \ttexto", "' \ttexto")]
        [InlineData(" \rtexto", "\"' \rtexto\"")]
        [InlineData(" \ntexto", "\"' \ntexto\"")]
        public void Csv_neutraliza_formulas_e_controles_em_textos_preservando_numeros(string texto, string esperado)
        {
            var no = No(1, 100);
            no.Categoria = texto; no.Tipo = texto; no.Sistema = texto; no.Observacao = texto; no.CotaInicialMm = -12.5;
            var r = new ResultadoDiagnostico { Componentes = new[] { no }, Avisos = new[] { texto }, Parcial = true };
            var csv = RelatorioDiagnostico.ParaCsv(r);
            Assert.Contains(";" + esperado + ";" + esperado + ";" + esperado + ";", csv);
            Assert.EndsWith(";" + esperado + ";" + esperado + Environment.NewLine, csv);
            Assert.Contains(";-12,5;", csv);
            Assert.DoesNotContain(";'-12,5;", csv);
        }

    }
}
