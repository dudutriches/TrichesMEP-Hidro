using System;
using System.Collections.Generic;
using System.Linq;
using TrichesMEP.Hidro.Core.Diagnostico;
using Xunit;

namespace TrichesMEP.Hidro.Core.Tests.Diagnostico
{
    public class DiagnosticoPortasTests
    {
        private static PortaRede Porta(int elemento = 1, int conector = 0) => new PortaRede
        {
            ElementoId = elemento, ConectorId = conector, Dominio = "DomainPiping", Tipo = "End",
            Forma = "Round", ClassificacaoSistema = "DomesticColdWater", PosicaoMm = new[] { 0d, 0d, 0d },
            Normal = new[] { 1d, 0d, 0d }, DiametroGeometricoMm = 25, Conectada = true,
            ReferenciasCompletas = true, Referencias = new[] { Referencia() }
        };

        private static ReferenciaPortaRede Referencia() => new ReferenciaPortaRede
        {
            ElementoId = 2, ConectorId = 0, Dominio = "DomainPiping", Tipo = "End", Forma = "Round",
            PosicaoMm = new[] { 0d, 0d, 0d }, Normal = new[] { -1d, 0d, 0d }, DiametroGeometricoMm = 25,
            Conectada = true, Reciproca = true, ReferenciaReciproca = true
        };

        private static IReadOnlyList<AchadoDiagnostico> Analisar(params PortaRede[] portas) =>
            AnalisadorPortas.Analisar(new ResultadoDiagnostico
            {
                Componentes = portas.GroupBy(p => p.ElementoId).Select(g =>
                    new ComponenteRede { Id = g.Key, Portas = g.ToArray() }).ToArray()
            });

        [Fact]
        public void Par_fisico_reciproco_coincidente_nao_gera_alerta_e_aceita_id_zero()
        {
            Assert.Empty(Analisar(Porta()));
        }

        [Fact]
        public void Referencia_sem_reciprocidade_identifica_as_duas_portas()
        {
            var p = Porta(); p.Referencias[0].ReferenciaReciproca = false;
            var a = Assert.Single(Analisar(p));
            Assert.Equal("RECIPROCIDADE", a.Codigo); Assert.Equal("Atenção", a.Situacao);
            Assert.Equal(1, a.ElementoId); Assert.Equal(0, a.ConectorId);
            Assert.Equal(2, a.ElementoRemotoId); Assert.Equal(0, a.ConectorRemotoId);
        }

        [Fact]
        public void IsConnectedTo_reverso_falso_nao_passa_com_AllRefs_reciproco()
        {
            var p = Porta(); p.Referencias[0].Reciproca = false;
            Assert.Contains(Analisar(p), a => a.Codigo == "RECIPROCIDADE" && a.Situacao == "Atenção");
        }

        [Fact]
        public void Reciprocidade_ilegivel_fica_nao_avaliada()
        {
            var p = Porta(); p.Referencias[0].Reciproca = null;
            Assert.Contains(Analisar(p), a => a.Codigo == "RECIPROCIDADE" && a.Situacao == "Não avaliado");
        }

        [Fact]
        public void Estado_desconectado_com_par_fisico_confirmado_gera_inconsistencia()
        {
            var p = Porta(); p.Conectada = false;
            Assert.Contains(Analisar(p), a => a.Codigo == "ESTADO_CONEXAO" && a.Situacao == "Atenção");
        }

        [Fact]
        public void Estado_conectado_sem_referencias_completas_nao_inventa_ponta_aberta()
        {
            var p = Porta(); p.Referencias = Array.Empty<ReferenciaPortaRede>(); p.ReferenciasCompletas = false;
            var achados = Analisar(p);
            Assert.Contains(achados, a => a.Codigo == "LEITURA_PORTA" && a.Situacao == "Não avaliado");
            Assert.DoesNotContain(achados, a => a.Codigo == "PORTA_ABERTA" || a.Codigo == "ESTADO_CONEXAO");
        }

        [Fact]
        public void Estado_conectado_sem_par_fisico_com_leitura_completa_e_inconsistente()
        {
            var p = Porta(); p.Referencias = Array.Empty<ReferenciaPortaRede>();
            Assert.Contains(Analisar(p), a => a.Codigo == "ESTADO_CONEXAO" && a.Situacao == "Atenção");
        }

        [Theory]
        [InlineData(0.999, false)]
        [InlineData(1.0, false)]
        [InlineData(1.001, true)]
        public void Afastamento_aplica_limite_tecnico_em_milimetros(double distancia, bool alerta)
        {
            var p = Porta(); p.Referencias[0].PosicaoMm = new[] { distancia, 0d, 0d };
            var a = Analisar(p).SingleOrDefault(x => x.Codigo == "AFASTAMENTO_PORTAS");
            Assert.Equal(alerta, a != null);
            if (alerta) { Assert.Equal(distancia, a.Medicao); Assert.Equal(1d, a.Tolerancia); Assert.Equal("mm", a.Unidade); }
        }

        [Fact]
        public void Afastamento_mede_distancia_tridimensional()
        {
            var p = Porta(); p.Referencias[0].PosicaoMm = new[] { 0d, 3d, 4d };
            var a = Assert.Single(Analisar(p)); Assert.Equal(5d, a.Medicao);
        }

        [Theory]
        [InlineData(4.999, false)]
        [InlineData(5.0, false)]
        [InlineData(5.001, true)]
        [InlineData(90.0, true)]
        [InlineData(180.0, true)]
        public void Orientacao_mede_desvio_da_oposicao_sem_inferir_fluxo(double graus, bool alerta)
        {
            var p = Porta(); double r = graus * Math.PI / 180;
            p.Referencias[0].Normal = new[] { -2 * Math.Cos(r), 2 * Math.Sin(r), 0d };
            var a = Analisar(p).SingleOrDefault(x => x.Codigo == "ORIENTACAO_PORTAS");
            Assert.Equal(alerta, a != null);
            if (alerta) { Assert.Equal(graus, a.Medicao.Value, 7); Assert.Equal(5d, a.Tolerancia); Assert.Equal("graus", a.Unidade); }
        }

        [Theory]
        [InlineData(25.099, false)]
        [InlineData(25.1, false)]
        [InlineData(25.101, true)]
        public void Diferenca_geometrica_nao_e_chamada_de_DN(double remoto, bool alerta)
        {
            var p = Porta(); p.Referencias[0].DiametroGeometricoMm = remoto;
            var a = Analisar(p).SingleOrDefault(x => x.Codigo == "DIAMETRO_GEOMETRICO");
            Assert.Equal(alerta, a != null);
            if (alerta) { Assert.Equal(0.1, a.Tolerancia); Assert.Equal("mm", a.Unidade); Assert.Contains("geométric", a.Mensagem); }
        }

        [Fact]
        public void Diametro_nominal_do_dono_nao_substitui_diametro_de_porta()
        {
            var p = Porta();
            var r = new ResultadoDiagnostico { Componentes = new[] {
                new ComponenteRede { Id = 1, DiametroMm = 22, Portas = new[] { p } } } };
            Assert.Empty(AnalisadorPortas.Analisar(r));
        }

        [Fact]
        public void Dominio_divergente_gera_achado_tecnico()
        {
            var p = Porta(); p.Referencias[0].Dominio = "DomainHvac";
            Assert.Contains(Analisar(p), a => a.Codigo == "DOMINIO_PORTAS" && a.Situacao == "Atenção");
        }

        [Fact]
        public void Classificacao_de_sistema_nao_define_incompatibilidade()
        {
            var p = Porta(); p.ClassificacaoSistema = "Sanitary";
            Assert.Empty(Analisar(p));
        }

        [Theory]
        [InlineData(double.NaN)]
        [InlineData(double.PositiveInfinity)]
        [InlineData(double.NegativeInfinity)]
        public void Geometria_nao_finita_fica_nao_avaliada_sem_medicao(double invalido)
        {
            var p = Porta(); p.PosicaoMm[0] = invalido; p.Normal[0] = invalido; p.DiametroGeometricoMm = invalido;
            var achados = Analisar(p);
            foreach (string codigo in new[] { "AFASTAMENTO_PORTAS", "ORIENTACAO_PORTAS", "DIAMETRO_GEOMETRICO" })
            {
                var a = Assert.Single(achados, x => x.Codigo == codigo);
                Assert.Equal("Não avaliado", a.Situacao); Assert.Null(a.Medicao);
            }
        }

        [Fact]
        public void Geometria_ausente_ou_normal_nula_nao_vira_zero_valido()
        {
            var p = Porta(); p.PosicaoMm = null; p.Normal = new[] { 0d, 0d, 0d }; p.DiametroGeometricoMm = null;
            Assert.Equal(3, Analisar(p).Count(a => a.Situacao == "Não avaliado"));
        }

        [Fact]
        public void Referencia_logica_ou_fisicamente_nao_confirmada_nao_gera_erro_geometrico()
        {
            var p = Porta(); p.Conectada = false; p.Referencias[0].Conectada = false;
            p.Referencias[0].Reciproca = false; p.Referencias[0].PosicaoMm[0] = 500;
            Assert.DoesNotContain(Analisar(p), a => a.Codigo == "AFASTAMENTO_PORTAS" || a.Codigo == "RECIPROCIDADE");
        }

        [Fact]
        public void Porta_livre_de_CS_nao_e_erro_sem_contrato_funcional()
        {
            var p = Porta(); p.LimiteTravessia = true; p.Conectada = false;
            p.Referencias = Array.Empty<ReferenciaPortaRede>();
            var a = Assert.Single(Analisar(p));
            Assert.Equal("PORTA_ABERTA", a.Codigo); Assert.Equal("Não avaliado", a.Situacao);
        }

        [Fact]
        public void Multicircuito_nao_expande_BFS_nem_altera_totais_antigos()
        {
            var limite = Porta(2); limite.LimiteTravessia = true; limite.Referencias[0].ElementoId = 99;
            var lidos = new List<int>();
            var r = AnalisadorRede.Analisar(new[] { 1 }, id => {
                lidos.Add(id);
                return id == 1
                    ? new ComponenteRede { Id = 1, ComprimentoMm = 100, PontasAbertas = 1, Vizinhos = new[] { 2 } }
                    : new ComponenteRede { Id = 2, Portas = new[] { limite }, PontasAbertas = null };
            });
            AnalisadorPortas.Analisar(r);
            Assert.Equal(new[] { 1, 2 }, lidos); Assert.Equal(100, r.ComprimentoTotalMm);
            Assert.Equal(1, r.PontasAbertasConhecidas); Assert.False(r.Parcial);
        }

        [Fact]
        public void Mesmo_par_lido_dos_dois_lados_nao_duplica_achado()
        {
            var a = Porta(); a.Referencias[0].PosicaoMm[0] = 2;
            var b = Porta(2); b.PosicaoMm[0] = 2; b.Normal[0] = -1;
            b.Referencias[0].ElementoId = 1; b.Referencias[0].Normal[0] = 1;
            var achados = Analisar(b, a);
            Assert.Single(achados, x => x.Codigo == "AFASTAMENTO_PORTAS");
        }

        [Fact]
        public void Duas_portas_do_mesmo_dono_sao_pares_distintos()
        {
            var a = Porta(1, 0); a.Referencias[0].PosicaoMm[0] = 2;
            var b = Porta(1, 1); b.Referencias[0].ConectorId = 1; b.Referencias[0].PosicaoMm[0] = 3;
            Assert.Equal(2, Analisar(a, b).Count(x => x.Codigo == "AFASTAMENTO_PORTAS"));
        }

        [Fact]
        public void Ligacao_reversa_confirmada_impede_declarar_porta_aberta()
        {
            var p = Porta(); p.Conectada = false; p.Referencias[0].Conectada = false;
            p.Referencias[0].Reciproca = true;
            var achados = Analisar(p);
            Assert.Contains(achados, a => a.Codigo == "ESTADO_CONEXAO" && a.Situacao == "Atenção");
            Assert.Contains(achados, a => a.Codigo == "RECIPROCIDADE" && a.Situacao == "Atenção");
            Assert.DoesNotContain(achados, a => a.Codigo == "PORTA_ABERTA");
        }

        [Fact]
        public void Abertura_livre_confirmada_preserva_contagem_legada()
        {
            var p = Porta(); p.Conectada = false; p.Referencias = Array.Empty<ReferenciaPortaRede>();
            Assert.True(AnalisadorPortas.Abertura(p));
        }

        [Fact]
        public void Abertura_par_reciproco_confirmado_e_fechada()
        {
            Assert.False(AnalisadorPortas.Abertura(Porta()));
        }

        [Theory]
        [InlineData(false, false, true, true)]
        [InlineData(true, true, false, true)]
        [InlineData(true, true, true, false)]
        [InlineData(true, false, false, false)]
        [InlineData(false, true, true, true)]
        public void Abertura_contraditoria_nao_entra_em_pontas_conhecidas(bool estado, bool direta, bool reversa, bool referencia)
        {
            var p = Porta(); p.Conectada = estado; p.Referencias[0].Conectada = direta;
            p.Referencias[0].Reciproca = reversa; p.Referencias[0].ReferenciaReciproca = referencia;
            Assert.Null(AnalisadorPortas.Abertura(p));
        }

        [Theory]
        [InlineData("estado")]
        [InlineData("direta")]
        [InlineData("reversa")]
        [InlineData("referencia")]
        [InlineData("inventario")]
        [InlineData("referencias")]
        [InlineData("referencia_nula")]
        public void Abertura_indeterminada_nao_inventa_zero_nem_ponta_aberta(string campo)
        {
            var p = Porta();
            switch (campo)
            {
                case "estado": p.Conectada = null; break;
                case "direta": p.Referencias[0].Conectada = null; break;
                case "reversa": p.Referencias[0].Reciproca = null; break;
                case "referencia": p.Referencias[0].ReferenciaReciproca = null; break;
                case "inventario": p.ReferenciasCompletas = false; break;
                case "referencias": p.Referencias = null; break;
                case "referencia_nula": p.Referencias = new ReferenciaPortaRede[] { null }; break;
            }
            Assert.Null(AnalisadorPortas.Abertura(p));
        }

        [Fact]
        public void Limite_sem_inventario_por_falha_gera_achado_sem_inventar_conector()
        {
            var r = new ResultadoDiagnostico { Componentes = new[] {
                new ComponenteRede { Id = 42, LeituraIncompleta = true } } };
            var a = Assert.Single(AnalisadorPortas.Analisar(r));
            Assert.Equal("LEITURA_PORTA", a.Codigo); Assert.Equal("Não avaliado", a.Situacao);
            Assert.Equal(42, a.ElementoId); Assert.Null(a.ConectorId);
        }

        [Fact]
        public void Inventario_vazio_legado_sem_falha_nao_gera_alerta_novo()
        {
            var r = new ResultadoDiagnostico { Componentes = new[] { new ComponenteRede { Id = 42 } } };
            Assert.Empty(AnalisadorPortas.Analisar(r));
        }

        [Fact]
        public void Resultado_ausente_e_rejeitado()
        {
            Assert.Throws<ArgumentNullException>(() => AnalisadorPortas.Analisar(null));
        }
    }
}
