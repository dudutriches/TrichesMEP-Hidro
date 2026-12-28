using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.DB.Mechanical;
using TrichesMEP.Hidro.Core.Diagnostico;
using TrichesMEP.Hidro.Core.Geometria;

namespace TrichesMEP.Hidro.Revit
{
    /// <summary>Adapta somente leituras locais da API; acessórios, equipamentos e flexíveis encerram a travessia.</summary>
    public static class ColetorRede
    {
        public static ComponenteRede Ler(Document doc, int id)
        {
            if (doc == null) throw new ArgumentNullException(nameof(doc));
            if (id <= 0) throw new ArgumentOutOfRangeException(nameof(id), "O ID deve ser positivo.");
            if (!doc.IsValidObject) throw new InvalidOperationException("O documento do diagnóstico não está mais disponível.");
            Element elemento = doc.GetElement(new ElementId(id));
            if (elemento == null) return null;
            if (!doc.Equals(elemento.Document))
                throw new InvalidOperationException("O elemento não pertence ao documento do diagnóstico.");

            var leitura = new Leitura(doc, new ComponenteRede { Id = id });
            ComponenteRede dado = leitura.Dado;
            dado.Categoria = leitura.Obter(() => elemento.Category?.Name, "Categoria");
            dado.Tipo = leitura.Obter(() => doc.GetElement(elemento.GetTypeId())?.Name, "Tipo");
            dado.Sistema = leitura.Obter(() => elemento.get_Parameter(BuiltInParameter.RBS_SYSTEM_NAME_PARAM)?.AsString(), "Sistema");
            if (string.IsNullOrWhiteSpace(dado.Categoria)) leitura.Falhar("Categoria não disponível.");
            if (string.IsNullOrWhiteSpace(dado.Tipo)) leitura.Falhar("Tipo não disponível.");
            if (string.IsNullOrWhiteSpace(dado.Sistema)) leitura.Notas.Add("Sistema não disponível.");

            Pipe tubo = elemento as Pipe;
            bool? transita = leitura.Obter<bool?>(() => PodeAtravessar(elemento, leitura), "Classificação do componente");
            if (transita != true)
            {
                leitura.Notas.Add("Limite do escopo: portas inventariadas sem travessia; DN, eixo e pontas abertas não avaliados.");
                LerConexoes(doc, elemento, leitura, false);
                return leitura.Concluir();
            }

            dado.DiametroMm = leitura.Obter(() =>
            {
                Parameter parametro = elemento.get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM);
                return parametro != null && parametro.HasValue && parametro.StorageType == StorageType.Double
                    ? leitura.Mm(parametro.AsDouble(), "DN", true) : null;
            }, "DN");
            if (!dado.DiametroMm.HasValue)
            {
                if (tubo != null) leitura.Falhar("DN nominal não disponível.");
                else leitura.Notas.Add("DN nominal único não disponível para esta conexão.");
            }
            if (tubo != null) LerEixo(tubo, leitura);
            LerConexoes(doc, elemento, leitura, true);
            return leitura.Concluir();
        }

        // O DTO é por proprietário. Só conexões padrão declaradas como uma peça contínua podem unir suas portas.
        private static bool PodeAtravessar(Element elemento, Leitura leitura)
        {
            if (elemento is Pipe) return true;
            int? categoria = elemento.Category?.Id.IntegerValue;
            if (categoria == (int)BuiltInCategory.OST_PipeAccessory)
            {
                leitura.Notas.Add("Acessório de tubulação: limite; circuitos internos não avaliados.");
                return false;
            }
            if (categoria != (int)BuiltInCategory.OST_PipeFitting || !(elemento is FamilyInstance instancia))
                return false;
            var conexao = instancia.MEPModel as MechanicalFitting;
            if (conexao == null)
            {
                leitura.Notas.Add("Conexão sem MechanicalFitting identificável: limite; portas não atravessadas.");
                return false;
            }
            PartType parte = conexao.PartType;
            if (ConexaoContinua(parte))
            {
                leitura.Notas.Add("Travessia pela classificação nativa PartType." + parte + "; continuidade interna não ensaiada.");
                return true;
            }
            leitura.Notas.Add("Conexão PartType." + parte + " fora da lista de peças contínuas do piloto: limite.");
            return false;
        }

        private static bool ConexaoContinua(PartType parte) =>
            parte == PartType.Union || parte == PartType.Elbow || parte == PartType.Tee
            || parte == PartType.LateralTee || parte == PartType.Wye || parte == PartType.Cross
            || parte == PartType.Transition || parte == PartType.Cap || parte == PartType.EndCap;

        private static void LerEixo(Pipe tubo, Leitura leitura)
        {
            Curve eixo = leitura.Obter(() => (tubo.Location as LocationCurve)?.Curve, "Eixo do tubo");
            if (eixo == null)
            {
                leitura.Falhar("Eixo indisponível: comprimento, cotas e declividade não avaliados.");
                return;
            }
            ComponenteRede dado = leitura.Dado;
            dado.ComprimentoMm = leitura.Obter(() => leitura.Mm(eixo.Length, "Comprimento", true), "Comprimento do eixo");
            XYZ inicio = leitura.Obter(() => eixo.GetEndPoint(0), "Extremidade inicial do eixo");
            XYZ fim = leitura.Obter(() => eixo.GetEndPoint(1), "Extremidade final do eixo");
            if (inicio != null) dado.CotaInicialMm = leitura.Mm(inicio.Z, "Cota inicial");
            if (fim != null) dado.CotaFinalMm = leitura.Mm(fim.Z, "Cota final");
            if (inicio == null || fim == null)
            {
                leitura.Falhar("Extremidades indisponíveis: declividade não avaliada.");
                return;
            }
            if (!(eixo is Line))
            {
                leitura.Notas.Add("Eixo curvo: declividade uniforme não avaliada.");
                return;
            }
            double dx = fim.X - inicio.X;
            double dy = fim.Y - inicio.Y;
            dado.ProjecaoHorizontalMm = leitura.Mm(Math.Sqrt(dx * dx + dy * dy), "Projeção horizontal");
            if (dado.ProjecaoHorizontalMm <= ComponenteRede.ProjecaoMaximaDeTuboVerticalMm)
                leitura.Notas.Add(string.Format(CultureInfo.GetCultureInfo("pt-BR"),
                    "Tubo vertical/quase vertical (XY <= {0} mm): declividade percentual não avaliada.", ComponenteRede.ProjecaoMaximaDeTuboVerticalMm));
        }

        private static void LerConexoes(Document doc, Element elemento, Leitura leitura, bool atravessa)
        {
            var vizinhos = new HashSet<int>();
            var inventario = new List<PortaRede>();
            int abertas = 0;
            int extremidades = 0;
            bool completas = true;
            try
            {
                ConnectorManager gerente = elemento is MEPCurve curva
                    ? curva.ConnectorManager : (elemento as FamilyInstance)?.MEPModel?.ConnectorManager;
                if (gerente == null)
                {
                    leitura.Falhar("Gerenciador de conectores indisponível: inventário de portas e pontas abertas indeterminados.");
                    return;
                }
                ConnectorSet portas = gerente.Connectors;
                if (portas == null)
                {
                    leitura.Falhar("Conectores indisponíveis: rede e pontas abertas indeterminadas.");
                    return;
                }
                foreach (Connector conector in portas)
                {
                    PortaRede porta = null;
                    int notasAntes = leitura.Notas.Count;
                    try
                    {
                        if (conector == null)
                        {
                            completas = false;
                            leitura.Falhar("Conector nulo: pontas abertas indeterminadas.");
                            continue;
                        }
                        if (!FisicoPiping(conector)) continue;
                        porta = FotografarPorta(conector, elemento.Id.IntegerValue, !atravessa, leitura);
                        inventario.Add(porta);
                        bool ponta = conector.ConnectorType == ConnectorType.End;
                        if (ponta) extremidades++;
                        bool? aberta = LerPorta(doc, elemento, conector, porta, atravessa, vizinhos, leitura);
                        if (!aberta.HasValue) completas = false;
                        else if (ponta && aberta.Value) abertas++;
                    }
                    catch (Exception ex) when (doc.IsValidObject && FalhaLocal(ex))
                    {
                        completas = false;
                        leitura.Falhar("Conector não lido: " + ex.Message);
                    }
                    finally
                    {
                        if (porta != null) porta.Observacao = string.Join(" ", leitura.Notas.Skip(notasAntes).Distinct());
                    }
                }
            }
            catch (Exception ex) when (doc.IsValidObject && FalhaLocal(ex))
            {
                completas = false;
                leitura.Falhar("Conectores parcialmente lidos: " + ex.Message);
            }
            leitura.Dado.Portas = inventario.OrderBy(p => p.ConectorId).ToArray();
            // Inventariar portas de um limite não autoriza unir ou percorrer seus circuitos.
            leitura.Dado.Vizinhos = atravessa ? vizinhos.OrderBy(v => v).ToArray() : Array.Empty<int>();
            if (!atravessa) return;
            if (extremidades == 0)
            {
                completas = false;
                leitura.Falhar("Nenhum conector físico End legível: pontas abertas indeterminadas.");
            }
            leitura.Dado.PontasAbertas = completas ? (int?)abertas : null;
        }

        private static PortaRede FotografarPorta(Connector conector, int elementoId, bool limite, Leitura leitura)
        {
            var porta = new PortaRede
            {
                ElementoId = elementoId,
                ConectorId = leitura.Obter<int?>(() => conector.Id, "Identidade da porta") ?? -1,
                Dominio = leitura.Obter(() => conector.Domain.ToString(), "Domínio da porta"),
                Tipo = leitura.Obter(() => conector.ConnectorType.ToString(), "Tipo da porta"),
                Forma = leitura.Obter(() => conector.Shape.ToString(), "Forma da porta"),
                Conectada = leitura.Obter<bool?>(() => conector.IsConnected, "Estado da porta"),
                PosicaoMm = leitura.Obter(() => Coordenadas(conector.Origin, true, leitura), "Posição da porta"),
                Normal = leitura.Obter(() => Coordenadas(conector.CoordinateSystem?.BasisZ, false, leitura), "Normal da porta"),
                LimiteTravessia = limite
            };
            if (porta.Forma == PortaRede.FormaRedonda)
                porta.DiametroGeometricoMm = leitura.Obter(() => leitura.Mm(2 * conector.Radius, "Diâmetro geométrico da porta", true), "Diâmetro geométrico da porta");
            // PipeSystemType é indefinido para portas desconectadas; não usar o nome como função hidráulica.
            if (porta.Dominio == Domain.DomainPiping.ToString() && porta.Conectada == true)
                porta.ClassificacaoSistema = leitura.Obter(() => conector.PipeSystemType.ToString(), "Classificação nativa da porta");
            return porta;
        }

        private static double[] Coordenadas(XYZ valor, bool emMm, Leitura leitura)
        {
            if (valor == null) return null;
            double fator = emMm ? Medida.MmPorPe : 1;
            var valores = new[] { valor.X * fator, valor.Y * fator, valor.Z * fator };
            if (valores.Any(v => !Medida.Finito(v)))
            {
                leitura.Falhar("Coordenadas de porta não finitas; geometria indeterminada.");
                return null;
            }
            return valores;
        }

        // AllRefs também contém ligações lógicas; somente pares físicos confirmados podem gerar vizinhos.
        private static bool? LerPorta(Document doc, Element elemento, Connector conector, PortaRede porta,
            bool atravessa, HashSet<int> vizinhos, Leitura leitura)
        {
            bool completa = true;
            var pares = new List<ReferenciaPortaRede>();
            porta.Referencias = pares;
            ConnectorSet referencias = conector.AllRefs;
            if (referencias == null)
            {
                leitura.Falhar("Referências de conector indisponíveis: rede e pontas abertas indeterminadas.");
                return null;
            }
            foreach (Connector referencia in referencias)
            {
                try
                {
                    if (referencia == null)
                    {
                        completa = false;
                        leitura.Falhar("Referência de conector nula: pontas abertas indeterminadas.");
                        continue;
                    }
                    // Registrar domínio divergente para diagnóstico, sem adicioná-lo à travessia piping.
                    if (!Fisico(referencia)) continue;
                    Element dono = referencia.Owner;
                    if (dono == null)
                    {
                        completa = false;
                        leitura.Falhar("Referência física sem proprietário: pontas abertas indeterminadas.");
                        continue;
                    }
                    if (!doc.Equals(dono.Document))
                    {
                        completa = false;
                        leitura.Falhar("Referência física fora do documento ativo ignorada.");
                        continue;
                    }
                    if (dono.Id.IntegerValue == elemento.Id.IntegerValue || dono is MEPSystem) continue;
                    int id = dono.Id.IntegerValue;
                    if (id <= 0)
                    {
                        completa = false;
                        leitura.Falhar("Referência física com ID inválido ignorada.");
                        continue;
                    }
                    PortaRede remota = FotografarPorta(referencia, id, true, leitura);
                    var par = new ReferenciaPortaRede
                    {
                        ElementoId = id, ConectorId = remota.ConectorId, Dominio = remota.Dominio,
                        Tipo = remota.Tipo, Forma = remota.Forma, PosicaoMm = remota.PosicaoMm,
                        Normal = remota.Normal, DiametroGeometricoMm = remota.DiametroGeometricoMm,
                        Conectada = leitura.Obter<bool?>(() => conector.IsConnectedTo(referencia), "Ligação física da porta"),
                        Reciproca = leitura.Obter<bool?>(() => referencia.IsConnectedTo(conector), "Ligação física reversa"),
                        ReferenciaReciproca = leitura.Obter(() => ContemReferencia(doc, referencia, elemento.Id.IntegerValue, porta.ConectorId), "Referência reversa")
                    };
                    pares.Add(par);
                    if (!par.Conectada.HasValue) completa = false;
                    if (par.Conectada != true || !FisicoPiping(referencia)) continue;
                    if (atravessa) vizinhos.Add(id);
                }
                catch (Exception ex) when (doc.IsValidObject && FalhaLocal(ex))
                {
                    completa = false;
                    leitura.Falhar("Referência de conector não lida: " + ex.Message);
                }
            }
            porta.Referencias = pares.OrderBy(r => r.ElementoId).ThenBy(r => r.ConectorId).ToArray();
            // A completude de AllRefs é distinta da coerência do estado físico.
            porta.ReferenciasCompletas = completa;
            bool? aberta = AnalisadorPortas.Abertura(porta);
            if (!aberta.HasValue)
                leitura.Falhar("Estado físico contraditório ou leitura reversa incompleta: pontas abertas indeterminadas.");
            return aberta;
        }

        private static bool? ContemReferencia(Document doc, Connector remoto, int elementoId, int conectorId)
        {
            if (conectorId < 0) return null;
            ConnectorSet referencias = remoto.AllRefs;
            if (referencias == null) return null;
            bool completa = true;
            foreach (Connector referencia in referencias)
            {
                if (referencia == null) { completa = false; continue; }
                Element dono = referencia.Owner;
                if (dono == null) { completa = false; continue; }
                if (doc.Equals(dono.Document) && dono.Id.IntegerValue == elementoId && referencia.Id == conectorId)
                    return true;
            }
            return completa ? (bool?)false : null;
        }

        private static bool FisicoPiping(Connector conector) => conector != null && conector.Domain == Domain.DomainPiping && Fisico(conector);

        private static bool Fisico(Connector conector)
        {
            if (conector == null) return false;
            ConnectorType tipo = conector.ConnectorType;
            return tipo == ConnectorType.End || tipo == ConnectorType.Curve || tipo == ConnectorType.Physical;
        }
        // Falhas locais documentadas viram dados parciais. Erros internos, memória e demais falhas globais propagam.
        private static bool FalhaLocal(Exception ex) =>
            ex is Autodesk.Revit.Exceptions.InvalidOperationException || ex is Autodesk.Revit.Exceptions.ArgumentException
            || ex is InvalidOperationException || ex is ArgumentException;

        private sealed class Leitura
        {
            private readonly Document doc;
            public readonly ComponenteRede Dado;
            public readonly List<string> Notas = new List<string>();

            public Leitura(Document documento, ComponenteRede dado) { doc = documento; Dado = dado; }

            public T Obter<T>(Func<T> obter, string campo)
            {
                try { return obter(); }
                catch (Exception ex) when (doc.IsValidObject && FalhaLocal(ex))
                {
                    Falhar(campo + " não lido: " + ex.Message);
                    return default(T);
                }
            }

            public double? Mm(double pes, string campo, bool positivo = false)
            {
                double mm = pes * Medida.MmPorPe;
                if (!Medida.Finito(mm) || (positivo && mm <= 0))
                {
                    Falhar(campo + " inválido: valor não disponível.");
                    return null;
                }
                return mm;
            }

            public void Falhar(string motivo)
            {
                Dado.LeituraIncompleta = true;
                Notas.Add(motivo);
            }

            public ComponenteRede Concluir()
            {
                Dado.Observacao = string.Join(" ", Notas.Distinct());
                return Dado;
            }
        }
    }
}
