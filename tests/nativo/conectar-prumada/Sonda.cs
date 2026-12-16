// Sonda do Conectar Prumada (Ponte Claude, Revit 2023). C# 5: compila com o csc do .NET Framework.
// Abre a cópia de QA em segundo plano, monta cada caso dentro de um TransactionGroup, desfaz tudo e fecha sem salvar.
// Chama por reflexão MontadorConexaoPrumada.Montar e, para a ponta livre, MontadorVentilacaoRamal.Montar.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Web.Script.Serialization;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Mechanical;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;

public class TaskCommand
{
    public static string Run(UIApplication app, string root)
    {
        var builds = File.ReadAllLines(Path.Combine(root, "binarios.txt")).Select(l => {
            var dados = l.Split('|'); var file = Path.Combine(root, dados[0]); var nome = AssemblyName.GetAssemblyName(file);
            var all = AppDomain.CurrentDomain.GetAssemblies().Where(a => !a.IsDynamic && a.FullName == nome.FullName).ToArray();
            if (all.Any(a => a.ManifestModule.ModuleVersionId != Guid.Parse(dados[1]))) throw new Exception("Revisão em memória divergente.");
            return all.FirstOrDefault() ?? Assembly.Load(File.ReadAllBytes(file));
        }).ToArray();
        ResolveEventHandler resolver = (s, e) => builds.FirstOrDefault(a => a.FullName == e.Name);
        AppDomain.CurrentDomain.AssemblyResolve += resolver;
        try { return new JavaScriptSerializer { MaxJsonLength = 16000000 }.Serialize(Bancada.Executar(app, root, builds)); }
        finally { AppDomain.CurrentDomain.AssemblyResolve -= resolver; }
    }
}

internal static class Bancada
{
    const double Mm = 304.8;
    const RoutingPreferenceRuleGroupType Juncoes = RoutingPreferenceRuleGroupType.Junctions;
    const string LigacaoEmConexao = "Ligação em Conexão";
    const string Ns = "TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria.";
    static readonly double X0 = 150000 / Mm;
    static readonly double VerticalZ = Math.Cos(Math.PI / 180);

    static MethodInfo _conectar, _ventilar, _ler;
    static Document _doc;
    static Level _nivel;
    static PipeType _tipo, _tipoSemJuncao;
    static PipingSystemType _sanit;
    static ElementId _vent, _ventSegundo;
    static View _planta, _vista3d;
    static double _y;
    static readonly Dictionary<string, int> Referencia = new Dictionary<string, int>();

    // Um ramal de ventilação com ponta livre (U horizontal da presa para a ponta, V = Z x U) e a prumada medida a partir dela.
    class Cena
    {
        public Pipe Tubo, Prumada;
        public XYZ Ponta, Presa, U, V, Eixo;
        public double Ox, Oy, Pct;
    }

    internal static object Executar(UIApplication app, string root, Assembly[] builds)
    {
        var cfg = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(Path.Combine(root, "config.json")));
        string modelo = (string)cfg["modelo"];
        if (!modelo.Contains("QA")) throw new Exception("A sonda só abre cópias de QA.");
        if (app.Application.Documents.Cast<Document>().Any(d => string.Equals(d.PathName, modelo, StringComparison.OrdinalIgnoreCase)))
            throw new Exception("A cópia de QA já está aberta.");
        _conectar = Tipo(builds, "MontadorConexaoPrumada").GetMethod("Montar", BindingFlags.Static | BindingFlags.NonPublic);
        _ventilar = Tipo(builds, "MontadorVentilacaoRamal").GetMethod("Montar", BindingFlags.Static | BindingFlags.NonPublic);
        _ler = Tipo(builds, "LeituraPrumadaVentilacao").GetMethod("Ler", BindingFlags.Static | BindingFlags.NonPublic);
        Referencia.Clear(); _y = 0;

        _doc = app.Application.OpenDocumentFile(modelo);
        var casos = new List<object>();
        var naoTestados = new List<string>();
        var r = new Dictionary<string, object>();
        r["modelo"] = modelo; r["naoTestados"] = naoTestados; r["casos"] = casos;
        bool restaurado = false;
        try
        {
            int total0 = Total(_doc);
            _vent = Sistemas(MEPSystemClassification.Vent).First().Id;
            r["sistemasVent"] = Sistemas(MEPSystemClassification.Vent).Select(s => s.Name).ToArray();
            _sanit = Sistemas(MEPSystemClassification.Sanitary).First();
            _tipo = TipoDeEsgoto();
            var niveis = new FilteredElementCollector(_doc).OfClass(typeof(Level)).Cast<Level>().OrderBy(l => l.Elevation).ToArray();
            // O montador mede do pavimento (LEVEL_IS_BUILDING_STORY), ou de qualquer nível se nenhum estiver marcado.
            var pavimentos = niveis.Where(l => l.get_Parameter(BuiltInParameter.LEVEL_IS_BUILDING_STORY) != null &&
                l.get_Parameter(BuiltInParameter.LEVEL_IS_BUILDING_STORY).AsInteger() == 1).OrderBy(l => l.ProjectElevation).ToArray();
            _nivel = pavimentos.Length > 0 ? pavimentos.First() : niveis.OrderBy(l => l.ProjectElevation).First();
            _planta = new FilteredElementCollector(_doc).OfClass(typeof(ViewPlan)).Cast<ViewPlan>().First(v => !v.IsTemplate);
            r["tipo"] = _tipo.Name; r["juncoes"] = Regras(_tipo);
            r["niveis"] = niveis.Select(l => (object)new Dictionary<string, object> {
                { "nome", l.Name }, { "elevacaoMm", Math.Round(l.Elevation * Mm, 1) }, { "projetoMm", Math.Round(l.ProjectElevation * Mm, 1) },
                { "pavimento", l.get_Parameter(BuiltInParameter.LEVEL_IS_BUILDING_STORY) != null && l.get_Parameter(BuiltInParameter.LEVEL_IS_BUILDING_STORY).AsInteger() == 1 } }).ToList();
            r["nivelDeEnsaio"] = _nivel.Name;
            using (var g = new TransactionGroup(_doc, "Sonda Conectar Prumada"))
            {
                g.Start();
                try
                {
                    Tx(delegate {
                        _vista3d = View3D.CreateIsometric(_doc, new FilteredElementCollector(_doc).OfClass(typeof(ViewFamilyType))
                            .Cast<ViewFamilyType>().First(t => t.ViewFamily == ViewFamily.ThreeDimensional).Id);
                        var ventilacao = (PipingSystemType)_doc.GetElement(_vent);
                        _ventSegundo = ventilacao.Duplicate(ventilacao.Name + " QA-2").Id;
                        // Tipo sem nenhuma junção: a prumada dele não tem Y 100 x 40.
                        _tipoSemJuncao = (PipeType)_tipo.Duplicate(_tipo.Name + " QA-sem-Y");
                        var m = _tipoSemJuncao.RoutingPreferenceManager;
                        while (m.GetNumberOfRules(Juncoes) > 0) m.RemoveRule(Juncoes, 0);
                    });
                    CasosDaSonda(casos);
                }
                catch (Exception e) { r["erro"] = e.ToString(); }
                finally { if (g.GetStatus() == TransactionStatus.Started) g.RollBack(); }
            }
            r["totalAntes"] = total0; r["totalDepois"] = Total(_doc);
            restaurado = Total(_doc) == total0;
        }
        finally { r["fechado"] = _doc.Close(false); }
        r["restaurado"] = restaurado;
        // Não testado não é falha: sai na lista do topo, e o "ok" do caso diz "naoTestado" em vez de true.
        naoTestados.AddRange(casos.Cast<Dictionary<string, object>>().Where(c => c.ContainsKey("naoTestado"))
            .Select(c => c["nome"] + ": " + c["naoTestado"]));
        r["falhas"] = casos.Cast<Dictionary<string, object>>().Where(c => false.Equals(c["ok"])).Select(c => (string)c["nome"]).ToList();
        return r;
    }

    // ------------------------------------------------------------------ casos

    static void CasosDaSonda(List<object> casos)
    {
        // 1. a = 1000, b = 500, forma 0, planta: SegueEVira, junção a 1,20 m, dois trechos de prumada.
        Caso(casos, "l1-planta", "SegueEVira; junção a 1,20 m; topo 45°; pé 89,43°; subida no prumo; prumada em dois trechos no mesmo eixo e DN", caso => {
            var cn = ViaVentilar(0, ProximoY());
            Prumada(cn, 1000, 500, 100, _tipo, _vent, 0);
            var t = Tentar(caso, "forma0", cn, 0, 1200, _planta, false);
            ChecarMontagem(caso, t, 1200, 2, 89.43);
            if (Montou(t))
            {
                Referencia["l1"] = (int)Num(t, "variacao");
                ChecarL1(caso, t, -1);
            }
        });

        // 2. A mesma geometria, forma 1.
        Caso(casos, "l2-planta", "ViraESegue", caso => {
            var cn = ViaVentilar(0, ProximoY());
            Prumada(cn, 1000, 500, 100, _tipo, _vent, 0);
            var t = Tentar(caso, "forma1", cn, 1, 1200, _planta, false);
            ChecarMontagem(caso, t, 1200, 2, 89.43);
            if (Montou(t))
            {
                Ver(caso, "a forma usada é a 1", Num(t, "formaUsada") == 1);
                ChecarLado(caso, t, -1, 0, "ViraESegue");
            }
        });

        // 3. Forma 0, desfazer, forma 1, desfazer, forma 0, desfazer.
        Caso(casos, "troca-de-l", "mesmas contagens de l1-planta; prumada inteira depois de cada RollBack", caso => {
            var cn = ViaVentilar(0, ProximoY());
            Prumada(cn, 1000, 500, 100, _tipo, _vent, 0);
            var ts = new[] { Tentar(caso, "forma0", cn, 0, 1200, _planta, false), Tentar(caso, "forma1", cn, 1, 1200, _planta, false),
                Tentar(caso, "forma0-de-novo", cn, 0, 1200, _planta, false) };
            Ver(caso, "as três montam", ts.All(Montou));
            Ver(caso, "o modelo e a prumada voltam inteiros depois de cada RollBack", ts.All(t => t.ContainsKey("desfeitoIgual") && (bool)t["desfeitoIgual"]));
            if (ts.All(Montou))
            {
                Ver(caso, "a forma 0 repete as contagens (" + Num(ts[0], "variacao") + " e " + Num(ts[2], "variacao") + ")", Num(ts[0], "variacao") == Num(ts[2], "variacao"));
                if (Referencia.ContainsKey("l1"))
                    Ver(caso, "as contagens são as de l1-planta (" + Referencia["l1"] + ")", Num(ts[0], "variacao") == Referencia["l1"]);
                Ver(caso, "a forma 1 sai com a prumada em dois trechos", Num(ts[1], "nTrechos") == 2);
            }
        });

        // 4. Ventilação em 3D ortográfica; desvio de 30 mm cabe no recuo: só o Reto.
        Caso(casos, "reto-3d", "Reto, a única forma", caso => {
            var cn = ViaVentilar(0, ProximoY());
            Prumada(cn, 1000, 30, 100, _tipo, _vent, 0);
            var t = Tentar(caso, "forma0", cn, 0, 1200, _vista3d, false);
            ChecarMontagem(caso, t, 1200, 2, 89.43);
            if (Montou(t)) Ver(caso, "uma só forma (formas=" + Num(t, "quantasFormas") + ")", Num(t, "quantasFormas") == 1 && Num(t, "formaUsada") == 0);
        });

        // 5. Prumada atrás da ponta.
        Caso(casos, "u-atras", "ViraESegue, lado +u", caso => {
            var cn = ViaVentilar(0, ProximoY());
            Prumada(cn, -600, 400, 100, _tipo, _vent, 0);
            var t = Tentar(caso, "forma0", cn, 0, 1200, _planta, false);
            ChecarMontagem(caso, t, 1200, 2, 89.43);
            if (Montou(t))
            {
                Ver(caso, "uma só forma (formas=" + Num(t, "quantasFormas") + ")", Num(t, "quantasFormas") == 1);
                ChecarLado(caso, t, 1, 0, "ViraESegue");
            }
        });

        // 6. l1-planta mantido; uma segunda ponta chega à mesma prumada pelo mesmo lado da 1ª.
        Caso(casos, "segunda-mesma-prumada", "junção a 1,50 m num lado livre, ou a recusa dos lados", caso => {
            var cn = ViaVentilar(0, ProximoY());
            Prumada(cn, 1000, 500, 100, _tipo, _vent, 0);
            var t1 = Tentar(caso, "primeira", cn, 0, 1200, _planta, true);
            Ver(caso, "a primeira monta", Montou(t1));
            if (!Montou(t1)) return;
            // A 2ª ponta chega pelo mesmo lado da 1ª (b = 2000 > 0, mesma geometria): o LadoLivre tem de desviar ou recusar.
            var c2 = ViaVentilar(cn.Ox - 1500 * cn.V.X, cn.Oy - 1500 * cn.V.Y);
            c2.Prumada = cn.Prumada; c2.Eixo = cn.Eixo;
            var t2 = Tentar(caso, "segunda", c2, 0, 1200, _planta, false);
            var j1 = Dic(t1, "juncaoUsada"); var j2 = Dic(t2, "juncaoUsada");
            Info(caso, "lado da 1a junção (u,v) = (" + Num(j1, "ladoU") + ", " + Num(j1, "ladoV") + ")");
            if (Montou(t2))
            {
                Info(caso, "lado da 2a junção (u,v) = (" + Num(j2, "ladoU") + ", " + Num(j2, "ladoV") + ")");
                var s1 = (double[])t1["subidaXYMm"]; var s2 = (double[])t2["subidaXYMm"];
                double dist = Math.Round(Math.Sqrt((s1[0] - s2[0]) * (s1[0] - s2[0]) + (s1[1] - s2[1]) * (s1[1] - s2[1])), 1);
                caso["distanciaEntreSubidasMm"] = dist; caso["ladoPrimeira"] = j1; caso["ladoSegunda"] = j2;
                Ver(caso, "a segunda monta a " + Num(t2, "alturaMm") + " mm, a 3 DN da primeira", Math.Abs(Num(t2, "alturaMm") - 1500) <= 1);
                Ver(caso, "a prumada fica em três trechos", Num(t2, "nTrechos") == 3);
                Ver(caso, "a 2a ligação vai para um lado livre (lados " + Num(j1, "ladoU") + "," + Num(j1, "ladoV") + " e " + Num(j2, "ladoU") + "," + Num(j2, "ladoV") +
                    "; subidas a " + dist + " mm)", j2 != null && (Math.Abs(Num(j1, "ladoU") - Num(j2, "ladoU")) > 0.15 || Math.Abs(Num(j1, "ladoV") - Num(j2, "ladoV")) > 0.15));
            }
            else Ver(caso, "a segunda recusa pelos lados: " + Texto(t2, "recusa"), Texto(t2, "recusa").Contains("Os lados da prumada"));
        });

        // 7. Luva da prumada a 1,25 m.
        Caso(casos, "luva-perto", "junção a 1,55 m", caso => {
            var cn = ViaVentilar(0, ProximoY());
            try { Prumada(cn, 1000, 500, 100, _tipo, _vent, 1250); }
            catch (Exception e) { caso["naoTestado"] = "luva da prumada: " + e.Message; return; }
            var t = Tentar(caso, "forma0", cn, 0, 1200, _planta, false);
            ChecarMontagem(caso, t, 1550, 3, 89.43);
        });

        // 8. Espera: monta a 1,40 m, apaga o que sai do braço e liga de novo.
        Caso(casos, "espera-serve", "NaEspera; nenhum corte novo", caso => {
            var cn = ViaVentilar(0, ProximoY());
            Prumada(cn, 1000, 500, 100, _tipo, _vent, 0);
            var t0 = Tentar(caso, "monta-a-1,40", cn, 0, 1400, _planta, true);
            Ver(caso, "a montagem inicial a 1,40 m funciona", Montou(t0));
            if (!Montou(t0)) return;
            Esperar(cn, true);
            // O pedido na cota exata da espera e o pedido abaixo dela ligam na espera, sem corte novo.
            foreach (var pedido in new[] { 1400.0, 1300.0 })
            {
                string metros = (pedido / 1000).ToString("0.00").Replace('.', ','), rotulo = "pedido de " + metros + " m";
                var t = Tentar(caso, "espera-a-" + metros, cn, 0, pedido, _planta, false);
                ChecarMontagem(caso, t, 1400, 2, 89.43);
                if (!Montou(t)) continue;
                Ver(caso, rotulo + ": usa a espera", (bool)t["naEspera"]);
                Ver(caso, rotulo + ": nenhum corte novo", Num(t, "nTrechosAntes") == Num(t, "nTrechos") && SequenciaIgual(t, "trechosAntes", "trechos"));
            }
        });

        // 9. Espera a 0,90 m e pedido de 1,20 m.
        Caso(casos, "espera-abaixo", "aviso com \"0,90 m\"; corte a 1,20 m", caso => {
            var cn = ViaVentilar(0, ProximoY());
            Prumada(cn, 1000, 500, 100, _tipo, _vent, 0);
            var t0 = Tentar(caso, "monta-a-0,90", cn, 0, 900, _planta, true);
            Ver(caso, "a montagem inicial a 0,90 m funciona", Montou(t0));
            if (!Montou(t0)) return;
            Esperar(cn, true);
            var t = Tentar(caso, "pede-1,20", cn, 0, 1200, _planta, false);
            ChecarMontagem(caso, t, 1200, 3, 89.43);
            if (Montou(t))
            {
                Ver(caso, "aviso: " + Texto(t, "aviso"), Texto(t, "aviso").Contains("0,90 m"));
                Ver(caso, "corte novo, sem usar a espera", !(bool)t["naEspera"]);
            }
        });

        // 10. Espera voltada para +u e o novo tubo chegando por -u, com b = 0.
        Caso(casos, "espera-sem-L", "recusa \"Nenhum L chega à espera\"", caso => {
            var a = ViaVentilar(0, ProximoY());
            Prumada(a, -600, 400, 100, _tipo, _vent, 0);
            var t0 = Tentar(caso, "monta-espera", a, 0, 1200, _planta, true);
            Ver(caso, "a montagem inicial (u-atras) funciona", Montou(t0));
            if (!Montou(t0)) return;
            Esperar(a, false);
            var ponta = new XYZ(a.Eixo.X, a.Eixo.Y, a.Ponta.Z) - 1000 / Mm * a.U;
            var b = new Cena { Prumada = a.Prumada, Eixo = a.Eixo, Ponta = ponta, Presa = ponta - 2000 / Mm * a.U - new XYZ(0, 0, 20 / Mm), Ox = a.Ox, Oy = a.Oy };
            b.Tubo = Tubo(_vent, _tipo, 50, b.Presa, b.Ponta);
            Orientar(b);
            var t = Tentar(caso, "b-igual-0", b, 0, 1200, _planta, false);
            ChecarRecusa(caso, t, "Nenhum L chega à espera");
        });

        // 11. Prumada num segundo sistema de ventilação.
        Caso(casos, "outro-sistema", "liga; sistemas antes e depois no recibo", caso => {
            var cn = ViaVentilar(0, ProximoY());
            Prumada(cn, 1000, 500, 100, _tipo, _ventSegundo, 0);
            var t = Tentar(caso, "forma0", cn, 0, 1200, _planta, false);
            ChecarMontagem(caso, t, 1200, 2, 89.43);
        });

        // 12. Recusas: o motivo da tabela da Task 4, com o modelo e a prumada como estavam.
        Caso(casos, "recusas:prumada-dn40", "recusa \"A prumada (DN 40) é menor que a ventilação (DN 50)\"", caso => {
            var cn = ViaVentilar(0, ProximoY());
            Prumada(cn, 1000, 500, 40, _tipo, _vent, 0);
            ChecarRecusa(caso, Tentar(caso, "dn40", cn, 0, 1200, _planta, false), "é menor que a ventilação");
        });
        Caso(casos, "recusas:ponta-descendo", "recusa \"a ventilação desceria até a prumada\"", caso => {
            var cn = Direto(50, ProximoY(), -600, 0, -1);
            Prumada(cn, 1000, 500, 100, _tipo, _vent, 0);
            ChecarRecusa(caso, Tentar(caso, "descendo", cn, 0, 1200, _planta, false), "desceria");
        });
        Caso(casos, "recusas:nada-cabe", "recusa \"Nenhum L cabe entre a ponta e a prumada\"", caso => {
            var cn = ViaVentilar(0, ProximoY());
            // Prumada 30 mm atrás da ponta e 600 mm ao lado: |a| < 75 mm (vão livre DN100/DN50) recusa as três formas, qualquer que seja o recuo da subida.
            Prumada(cn, -30, 600, 100, _tipo, _vent, 0);
            ChecarRecusa(caso, Tentar(caso, "a-30-b600", cn, 0, 1200, _planta, false), "Nenhum L cabe");
        });
        Caso(casos, "recusas:dn40-sem-y40", "recusa citando a VENT-L01 (Ø50)", caso => {
            var cn = Direto(40, ProximoY(), -600, 0, 1);
            Prumada(cn, 1000, 500, 100, _tipoSemJuncao, _vent, 0);
            ChecarRecusa(caso, Tentar(caso, "dn40-sem-y", cn, 0, 1200, _planta, false), "VENT-L01");
        });
        Caso(casos, "recusas:ponta-alta", "recusa \"A ponta está alta demais\"", caso => {
            var cn = Direto(50, ProximoY(), 1100, 0, 1);
            Prumada(cn, 1000, 500, 100, _tipo, _vent, 0);
            ChecarRecusa(caso, Tentar(caso, "ponta-a-1,10", cn, 0, 1200, _planta, false), "alta demais");
        });

        // 13. Tubo a 30° do eixo X: o deslocamento do encaixe direto não pode recusar.
        Caso(casos, "diagonal", "monta como l1-planta; Ligar não recusa com \"deslocaria o eixo\"", caso => {
            var cn = Direto(50, ProximoY(), -600, 30, 1);
            Prumada(cn, 1000, 500, 100, _tipo, _vent, 0);
            var t = Tentar(caso, "forma0", cn, 0, 1200, _planta, false);
            if (!Montou(t)) Ver(caso, "não recusa pelo eixo: " + Texto(t, "recusa"), false);
            ChecarMontagem(caso, t, 1200, 2, 89.43);
            if (Montou(t)) ChecarLado(caso, t, 0, -1, "SegueEVira");
        });

        // 14. Tubo desenhado a 0%: a 1ª perna ganha luva e 1%.
        Caso(casos, "luva-na-ponta", "luva entre o tubo a 0% e o trecho a 1%, com quebra de até 0,573°", caso => {
            var cn = Direto(50, ProximoY(), -600, 0, 0);
            Prumada(cn, 1000, 500, 100, _tipo, _vent, 0);
            var t = Tentar(caso, "forma0", cn, 0, 1200, _planta, false);
            ChecarMontagem(caso, t, 1200, 2, 89.43);
            if (Montou(t))
            {
                var luva = t.ContainsKey("luva") ? (Dictionary<string, object>)t["luva"] : null;
                Ver(caso, "há luva na ponta" + (luva == null ? "" : " (" + luva["familia"] + " : " + luva["tipo"] + ", quebra " + luva["angulo"] + "°)"), luva != null);
                if (luva != null) Ver(caso, "quebra da luva até 0,573°", Num(luva, "angulo") <= 0.573 + 0.01);
            }
        });

        // 15. Como reto-3d, com o tubo a 2%.
        Caso(casos, "reto-2pc", "joelho do pé com 88,85° ± 0,5°", caso => {
            var cn = Direto(50, ProximoY(), -600, 0, 2);
            Prumada(cn, 1000, 30, 100, _tipo, _vent, 0);
            var t = Tentar(caso, "forma0", cn, 0, 1200, _vista3d, false);
            ChecarMontagem(caso, t, 1200, 2, 90 - Math.Atan(0.02) * 180 / Math.PI);
            if (Montou(t)) Ver(caso, "uma só forma (formas=" + Num(t, "quantasFormas") + ")", Num(t, "quantasFormas") == 1);
        });

        // 16. Tomada no corpo da prumada a 2,0 m; o pedido de 1,85 m cai a menos de 3 DN dela.
        Caso(casos, "tomada-no-corpo", "a leitura inclui a tomada; a junção fica a pelo menos 3 DN dela", caso => {
            var cn = ViaVentilar(0, ProximoY());
            Prumada(cn, 1000, 500, 100, _tipo, _vent, 0);
            try
            {
                double z = _nivel.ProjectElevation + 2000 / Mm;
                var fim = new XYZ(cn.Eixo.X, cn.Eixo.Y, z);
                var ramo = Tubo(_vent, _tipo, 50, fim + 600 / Mm * cn.V, fim);
                var porta = Ponta(ramo, fim);
                Tx(delegate { _doc.Create.NewTakeoffFitting(porta, cn.Prumada); });
            }
            catch (Exception e) { caso["naoTestado"] = "tomada (NewTakeoffFitting): " + e.Message; return; }
            var t = Tentar(caso, "pede-1,85", cn, 0, 1850, _planta, false);
            var lidas = (List<object>)t["pecasAntes"];
            Ver(caso, "a leitura inclui a tomada a 2,00 m", lidas.OfType<Dictionary<string, object>>().Any(p => Math.Abs(Num(p, "zMm") - 2000) <= 1 && p.ContainsKey("boca")));
            if (Montou(t))
            {
                ChecarMontagem(caso, t, Num(t, "alturaMm"), 2, 89.43);
                Ver(caso, "a junção cai a " + Num(t, "alturaMm") + " mm, a 3 DN (300 mm) ou mais da tomada", Math.Abs(Num(t, "alturaMm") - 2000) >= 299);
            }
            else if (Texto(t, "recusa").Contains("Não há altura livre")) Info(caso, "sem altura livre acima da tomada (limite do pavimento): " + Texto(t, "recusa"));
            else Ver(caso, "montou ou recusou por falta de altura: " + Texto(t, "recusa"), false);
            if (!Montou(t)) Ver(caso, "o modelo ficou como estava", t.ContainsKey("intacto") && (bool)t["intacto"]);
        });

        // 17. O espelho de l1-planta: a prumada do outro lado do tubo (b = -500).
        Caso(casos, "l1-espelho", "como l1-planta, com a junção do outro lado: SegueEVira, lado +v, mesmos ângulos e cotas", caso => {
            var cn = ViaVentilar(0, ProximoY());
            Prumada(cn, 1000, -500, 100, _tipo, _vent, 0);
            var t = Tentar(caso, "forma0", cn, 0, 1200, _planta, false);
            ChecarMontagem(caso, t, 1200, 2, 89.43);
            if (Montou(t))
            {
                ChecarL1(caso, t, 1);
                if (Referencia.ContainsKey("l1"))
                    Ver(caso, "as contagens são as de l1-planta (" + Referencia["l1"] + ")", Num(t, "variacao") == Referencia["l1"]);
            }
        });

        // 18. Um pavimento 50 mm acima do piso, abaixo da altura pedida, não é teto (decisão de 16/12).
        Caso(casos, "nivel-auxiliar", "como l1-planta com um pavimento 50 mm acima do piso: monta, junção a 1,20 m, não recusa", caso => {
            try
            {
                Tx(delegate {
                    // Level.Create recebe a cota no referencial do ProjectElevation (r1: somar o ponto-base errou em 1062 m).
                    var aux = Level.Create(_doc, _nivel.ProjectElevation + 50 / Mm);
                    double subiuMm = (aux.ProjectElevation - _nivel.ProjectElevation) * Mm;
                    if (Math.Abs(subiuMm - 50) > 1)
                        throw new Exception("o nível auxiliar nasceu a " + Math.Round(aux.ProjectElevation * Mm, 1) + " mm e o de ensaio está a " +
                            Math.Round(_nivel.ProjectElevation * Mm, 1) + " mm (ProjectElevation), " + Math.Round(subiuMm, 1) + " mm de diferença em vez de 50");
                    aux.get_Parameter(BuiltInParameter.LEVEL_IS_BUILDING_STORY).Set(1);
                    Info(caso, "nível auxiliar \"" + aux.Name + "\" a " + Math.Round(aux.ProjectElevation * Mm, 1) + " mm (ProjectElevation)");
                });
            }
            catch (Exception e) { caso["naoTestado"] = "criar o nível auxiliar: " + e.Message; return; }
            var cn = ViaVentilar(0, ProximoY());
            Prumada(cn, 1000, 500, 100, _tipo, _vent, 0);
            var t = Tentar(caso, "forma0", cn, 0, 1200, _planta, false);
            ChecarMontagem(caso, t, 1200, 2, 89.43);
            if (Montou(t)) ChecarL1(caso, t, -1);
        });
    }

    // ------------------------------------------------------------------ verificações

    static void ChecarMontagem(Dictionary<string, object> caso, Dictionary<string, object> t, double altura, int trechos, double grausDoPe)
    {
        if (!Montou(t)) { Ver(caso, "monta (recusou: " + Texto(t, "recusa") + ")", false); return; }
        if (t.ContainsKey("erroDeMedicao")) { Ver(caso, "a medição do modelo falhou: " + Texto(t, "erroDeMedicao"), false); return; }
        Ver(caso, "altura informada " + Num(t, "alturaMm") + " mm (esperada " + Math.Round(altura, 1) + ")", Math.Abs(Num(t, "alturaMm") - altura) <= 1);
        var j = Dic(t, "juncaoUsada");
        Ver(caso, "cota da junção medida no modelo " + Num(j, "cotaMm") + " mm, acima do nível de ensaio", j != null && Math.Abs(Num(j, "cotaMm") - altura) <= 1);
        var horizontais = ((List<object>)t["tubosNovos"]).Cast<Dictionary<string, object>>().Where(x => x.ContainsKey("aclivePct")).ToList();
        Ver(caso, "aclive de 0,999% ou mais, em direção à subida, em cada horizontal novo (" + horizontais.Count + ": " +
            string.Join("; ", horizontais.Select(x => Num(x, "aclivePct") + "%")) + ")", horizontais.All(x => Num(x, "aclivePct") >= 0.999));
        var clicado = Dic(t, "tuboClicado");
        if (clicado == null) Ver(caso, "o tubo clicado foi medido", false);
        else if ((bool)clicado["esticado"])
            Ver(caso, "aclive de 0,999% ou mais no tubo esticado (" + Num(clicado, "aclivePct") + "%)", Num(clicado, "aclivePct") >= 0.999);
        Ver(caso, "joelho de 45° no topo da subida (" + Num(t, "anguloTopo") + "°)", Math.Abs(Num(t, "anguloTopo") - 45) <= 1.2);
        Ver(caso, "joelho do pé (" + Num(t, "anguloPe") + "°, esperado " + Math.Round(grausDoPe, 3) + "°)", Math.Abs(Num(t, "anguloPe") - grausDoPe) <= 0.5);
        Ver(caso, "subida no prumo (" + Num(t, "prumoSubidaGraus") + "°)", Num(t, "prumoSubidaGraus") >= 0 && Num(t, "prumoSubidaGraus") <= 0.5);
        Ver(caso, "prumada em " + trechos + " trechos (achou " + Num(t, "nTrechos") + ")", Num(t, "nTrechos") == trechos);
        Ver(caso, "trechos no mesmo eixo (desvio " + Num(t, "desvioEixoMm") + " mm) e no mesmo DN", Num(t, "desvioEixoMm") <= 0.5 && Dns(t));
        Ver(caso, "nenhuma porta livre nas peças novas", Num(t, "portasLivresNovas") == 0);
        Ver(caso, "regras de junção na mesma ordem", t.ContainsKey("regrasIguais") && (bool)t["regrasIguais"]);
        if (t.ContainsKey("desfeitoIgual")) Ver(caso, "o RollBack devolve o modelo e a prumada", (bool)t["desfeitoIgual"]);
        var antes = (Dictionary<string, object>)t["redesAntes"]; var depois = (Dictionary<string, object>)t["redesDepois"];
        var redesAntes = (int[])antes["prumada"]; var redesDepois = (int[])depois["prumada"];
        if (redesAntes.Length > 0 && redesAntes[0] != -1)
        {
            string desc = "antes: prumada " + string.Join(",", redesAntes) + ", tubo " + antes["tubo"] + "; depois: prumada " + string.Join(",", redesDepois) + ", tubo " + depois["tubo"];
            if ((string)antes["sistemaPrumada"] == (string)antes["sistemaTubo"])
            {
                // Mesmo tipo de sistema: o Revit funde as redes; as metades e o tubo ficam todos numa só (sonda de 16/12).
                bool fundida = redesDepois.Length > 0 && redesDepois[0] != -1 && redesDepois.All(x => x == redesDepois[0]) && (int)depois["tubo"] == redesDepois[0];
                Ver(caso, "mesmo sistema: as metades da prumada e o tubo ficam numa só rede (" + desc + ")", fundida);
                if (fundida)
                    Info(caso, "rede que ficou depois da fusão: " + (redesDepois[0] == redesAntes[0] ? "a da prumada" :
                        redesDepois[0] == (int)antes["tubo"] ? "a do tubo" : "uma nova") + " (" + redesDepois[0] + ")");
            }
            else
            {
                Ver(caso, "sistemas diferentes: as metades da prumada ficam na rede original (" + desc + ")", redesDepois.All(x => x == redesAntes[0]));
                Ver(caso, "sistemas diferentes: o tubo fica na rede dele", (int)depois["tubo"] == (int)antes["tubo"]);
            }
        }
        else Info(caso, "prumada sem rede antes: PreservarRede não foi exercitado neste caso (depois: " + string.Join(",", redesDepois) + ")");
    }

    // O caso principal e o espelho dele: duas formas, e a 0 é o SegueEVira, que estica o tubo clicado, sem luva.
    static void ChecarL1(Dictionary<string, object> caso, Dictionary<string, object> t, double ladoV)
    {
        Ver(caso, "duas formas, a 0 é SegueEVira (formas=" + Num(t, "quantasFormas") + ")", Num(t, "quantasFormas") == 2 && Num(t, "formaUsada") == 0);
        ChecarLado(caso, t, 0, ladoV, "SegueEVira");
        Ver(caso, "não há luva na ponta", !t.ContainsKey("luva"));
        var clicado = Dic(t, "tuboClicado");
        Ver(caso, "o tubo clicado foi esticado (" + Num(clicado, "mm") + " mm)", clicado != null && (bool)clicado["esticado"]);
    }

    static bool Dns(Dictionary<string, object> t)
    {
        var dns = t["dnTrechosMm"] as List<double>;
        return dns != null && dns.Count == 1 && Math.Abs(dns[0] - 100) < 0.5;
    }

    static void ChecarLado(Dictionary<string, object> caso, Dictionary<string, object> t, double u, double v, string nome)
    {
        var j = Dic(t, "juncaoUsada");
        Ver(caso, nome + ": lado (u,v) = (" + Num(j, "ladoU") + ", " + Num(j, "ladoV") + "), esperado (" + u + ", " + v + ")",
            j != null && Math.Abs(Num(j, "ladoU") - u) < 0.15 && Math.Abs(Num(j, "ladoV") - v) < 0.15);
    }

    static void ChecarRecusa(Dictionary<string, object> caso, Dictionary<string, object> t, string trecho)
    {
        Ver(caso, "recusa com \"" + trecho + "\": " + Texto(t, "recusa"), !Montou(t) && Texto(t, "recusa").Contains(trecho));
        Ver(caso, "recusa do tipo RecusaVentilacao", Texto(t, "recusa").StartsWith("RecusaVentilacao"));
        Ver(caso, "modelo, prumada e regras intactos", t.ContainsKey("intacto") && (bool)t["intacto"]);
    }

    static bool SequenciaIgual(Dictionary<string, object> t, string a, string b)
    {
        var x = (List<string>)t[a]; var y = (List<string>)t[b];
        return x.SequenceEqual(y);
    }

    // ------------------------------------------------------------------ execução de um caso e de uma tentativa

    static void Caso(List<object> casos, string nome, string esperado, Action<Dictionary<string, object>> corpo)
    {
        var c = new Dictionary<string, object>(); c["nome"] = nome; c["esperado"] = esperado; casos.Add(c);
        var ver = new List<string>(); c["verificacoes"] = ver; c["tentativas"] = new List<object>();
        var ids = Ids(_doc);
        using (var g = new TransactionGroup(_doc, "Caso " + nome))
        {
            g.Start();
            try { corpo(c); }
            catch (Exception e) { c["erro"] = e.GetType().Name + ": " + e.Message; }
            finally { if (g.GetStatus() == TransactionStatus.Started) g.RollBack(); }
        }
        bool restaurado = Ids(_doc).SetEquals(ids);
        c["restaurado"] = restaurado;
        bool ok = restaurado && !c.ContainsKey("erro") && !ver.Any(v => v.StartsWith("FALHA")) &&
            (ver.Any(v => v.StartsWith("OK")) || c.ContainsKey("naoTestado"));
        c["ok"] = ok && c.ContainsKey("naoTestado") ? (object)"naoTestado" : ok;
    }

    // Monta num grupo próprio, mede e desfaz (ou mantém, se pedido). Uma recusa vai para o recibo com o estado do modelo.
    static Dictionary<string, object> Tentar(Dictionary<string, object> caso, string rotulo, Cena c, int forma, double alturaMm, View vista, bool manter)
    {
        var rec = new Dictionary<string, object>();
        rec["tentativa"] = rotulo; rec["forma"] = forma; rec["alturaPedidaMm"] = alturaMm;
        rec["vista"] = vista is ViewPlan ? "planta" : "3D";
        ((List<object>)caso["tentativas"]).Add(rec);
        var antes = Ids(_doc);
        var assin0 = Assinatura(c);
        var pontasAntes = PontasLivres(c);
        var tipoPrumada = (PipeType)_doc.GetElement(c.Prumada.GetTypeId());
        var regras0 = Regras(tipoPrumada);
        rec["pecasAntes"] = Leitura(c.Prumada);
        rec["redesAntes"] = Redes(c);
        rec["tubo"] = DescreverTubo(c);
        rec["trechosAntes"] = Trechos(c).Select(DescreverTrecho).ToList(); rec["nTrechosAntes"] = Trechos(c).Count;
        bool montou = false;
        using (var g = new TransactionGroup(_doc, "Tentativa " + rotulo))
        {
            g.Start();
            try
            {
                var r = Invocar(_conectar, _doc, c.Tubo, c.Ponta, vista, c.Prumada, alturaMm, forma);
                montou = true;
                rec["montou"] = true;
                rec["formaUsada"] = Campo(r, "Forma"); rec["quantasFormas"] = Campo(r, "QuantasFormas");
                rec["alturaMm"] = Math.Round((double)Campo(r, "AlturaMm"), 2); rec["piso"] = Campo(r, "Piso");
                if ((string)Campo(r, "Piso") != _nivel.Name)
                    Ver(caso, "o montador mediu do piso " + Campo(r, "Piso") + "; a sonda esperava " + _nivel.Name, false);
                rec["subiu"] = Campo(r, "Subiu"); rec["naEspera"] = Campo(r, "NaEspera"); rec["aviso"] = Campo(r, "Aviso");
                try { MedirNovos(rec, antes, c, pontasAntes); rec["regrasIguais"] = regras0.SequenceEqual(Regras(tipoPrumada)); }
                catch (Exception e) { rec["erroDeMedicao"] = e.ToString(); }
            }
            catch (Exception e)
            {
                rec["montou"] = false; rec["recusa"] = e.GetType().Name + ": " + e.Message;
                rec["intacto"] = Ids(_doc).SetEquals(antes) && Assinatura(c).SequenceEqual(assin0) && regras0.SequenceEqual(Regras(tipoPrumada));
            }
            if (montou && manter) g.Assimilate(); else g.RollBack();
        }
        if (!(montou && manter))
            rec["desfeitoIgual"] = Ids(_doc).SetEquals(antes) && Assinatura(c).SequenceEqual(assin0) && regras0.SequenceEqual(Regras(tipoPrumada));
        return rec;
    }

    // Tudo o que a montagem criou e o que mudou na prumada, medido no modelo e não pelo retorno do montador.
    static void MedirNovos(Dictionary<string, object> rec, HashSet<int> antes, Cena c, List<XYZ> pontasAntes)
    {
        rec["variacao"] = Ids(_doc).Count - antes.Count;
        var novos = Ids(_doc).Where(i => !antes.Contains(i)).Select(i => _doc.GetElement(new ElementId(i))).Where(e => e != null).ToList();
        var trechos = Trechos(c);
        rec["trechos"] = trechos.Select(DescreverTrecho).ToList(); rec["nTrechos"] = trechos.Count;
        rec["desvioEixoMm"] = trechos.Count == 0 ? 0 : Math.Round(trechos.Max(p => DesvioXY(p, c.Eixo)), 3);
        rec["dnTrechosMm"] = trechos.Select(p => Math.Round(p.Diameter * Mm, 1)).Distinct().ToList();
        rec["redesDepois"] = Redes(c);

        // Junções ligadas à prumada; a usada é a que tem uma boca ligada a uma peça nova.
        var juncoes = new List<FamilyInstance>();
        foreach (var p in trechos)
            foreach (var porta in Portas(p))
                foreach (var f in Vizinhos(porta).OfType<FamilyInstance>())
                    if (!juncoes.Any(x => x.Id.IntegerValue == f.Id.IntegerValue)) juncoes.Add(f);
        var lista = new List<object>();
        foreach (var f in juncoes)
        {
            var d = Peca(f, c);
            bool nova = !antes.Contains(f.Id.IntegerValue); d["nova"] = nova;
            var laterais = Portas(f).Where(p => !Axial(p)).ToArray();
            var usada = laterais.FirstOrDefault(p => p.IsConnected && Vizinhos(p).Any(o => !antes.Contains(o.Id.IntegerValue)));
            lista.Add(d);
            if (usada == null) continue;
            var lado = (Dictionary<string, object>)((List<object>)d["laterais"])[Array.IndexOf(laterais, usada)];
            foreach (var k in new[] { "ladoU", "ladoV", "abaixoDaHorizontalGraus", "dnMm", "cotaMm" }) if (lado.ContainsKey(k)) d[k] = lado[k];
            rec["juncaoUsada"] = d;
        }
        rec["juncoesDaPrumada"] = lista;

        // Peças e tubos novos.
        var pecas = new List<object>(); var tubos = new List<object>();
        var horizontais = new List<object[]>();
        Pipe subida = null; int livres = 0;
        foreach (var f in novos.OfType<FamilyInstance>())
        {
            var d = Peca(f, c); pecas.Add(d); livres += Portas(f).Count(p => LivreNova(p, pontasAntes));
            if (Portas(f).Length == 2 && Math.Abs(Num(d, "angulo")) < 5)
            {
                rec["luva"] = d;
            }
            if (Math.Abs(Num(d, "angulo") - 45) < 3) rec["ligacaoEmConexao"] = Parametro(f);
        }
        foreach (var p in novos.OfType<Pipe>())
        {
            var linha = ((LocationCurve)p.Location).Curve as Line; if (linha == null) continue;
            livres += Portas(p).Count(x => LivreNova(x, pontasAntes));
            var dir = linha.Direction; double h = Math.Sqrt(dir.X * dir.X + dir.Y * dir.Y);
            bool vertical = Math.Abs(dir.Z) >= 0.9; bool noEixo = DesvioXY(p, c.Eixo) <= 1;
            var t = new Dictionary<string, object>();
            t["mm"] = Math.Round(linha.Length * Mm, 1); t["dnMm"] = Math.Round(p.Diameter * Mm, 1);
            t["papel"] = vertical ? (noEixo ? "metade da prumada" : "subida") : "horizontal ou inclinado";
            if (vertical) t["prumoGraus"] = Math.Round(Math.Acos(Math.Min(1, Math.Abs(dir.Z))) * 180 / Math.PI, 3);
            else t["declividadePct"] = Math.Round(dir.Z / h * 100, 3);
            if (!vertical && Portas(p).Any(x => Vizinhos(x).OfType<FamilyInstance>().Any(f => juncoes.Any(j => j.Id.IntegerValue == f.Id.IntegerValue))))
                t["entreAsPecas"] = true;
            else if (!vertical) horizontais.Add(new object[] { t, linha.GetEndPoint(0), linha.GetEndPoint(1) });
            tubos.Add(t);
            if (vertical && !noEixo) { subida = p; t["recuoDoEixoMm"] = Math.Round(DesvioXY(p, c.Eixo), 1); rec["prumoSubidaGraus"] = t["prumoGraus"];
                var q = ((LocationCurve)p.Location).Curve.GetEndPoint(0); rec["subidaXYMm"] = new[] { Math.Round(q.X * Mm, 1), Math.Round(q.Y * Mm, 1) }; }
        }
        // Aclive de cada horizontal novo no sentido da subida: num L, toda perna chega mais perto do pé.
        if (subida != null)
        {
            var pe = ((LocationCurve)subida.Location).Curve.GetEndPoint(0);
            Func<XYZ, double> doPe = q => Math.Sqrt((q.X - pe.X) * (q.X - pe.X) + (q.Y - pe.Y) * (q.Y - pe.Y));
            foreach (var h in horizontais)
            {
                XYZ a = (XYZ)h[1], b = (XYZ)h[2];
                if (doPe(a) < doPe(b)) { var x = a; a = b; b = x; }
                ((Dictionary<string, object>)h[0])["aclivePct"] = Math.Round((b.Z - a.Z) / Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y)) * 100, 4);
            }
        }
        // O tubo clicado, da ponta presa para a livre: esticado se ficou mais comprido que o original.
        var eixoDoTubo = ((LocationCurve)c.Tubo.Location).Curve;
        XYZ p0 = eixoDoTubo.GetEndPoint(0), p1 = eixoDoTubo.GetEndPoint(1);
        if (p0.DistanceTo(c.Presa) > p1.DistanceTo(c.Presa)) { var x = p0; p0 = p1; p1 = x; }
        var clicado = new Dictionary<string, object>();
        clicado["mm"] = Math.Round(p0.DistanceTo(p1) * Mm, 1);
        clicado["esticado"] = p0.DistanceTo(p1) > c.Presa.DistanceTo(c.Ponta) + 1 / Mm;
        clicado["aclivePct"] = Math.Round((p1.Z - p0.Z) / Math.Sqrt((p1.X - p0.X) * (p1.X - p0.X) + (p1.Y - p0.Y) * (p1.Y - p0.Y)) * 100, 4);
        rec["tuboClicado"] = clicado;
        rec["pecasNovas"] = pecas; rec["tubosNovos"] = tubos; rec["portasLivresNovas"] = livres;
        rec["tuboEntrePecas"] = tubos.OfType<Dictionary<string, object>>().Any(t => t.ContainsKey("entreAsPecas"));
        if (subida != null)
        {
            // Pé = peça na ponta de baixo da subida; topo = a de cima.
            var portas = Portas(subida).OrderBy(p => p.Origin.Z).ToArray();
            var pe = Vizinhos(portas[0]).OfType<FamilyInstance>().FirstOrDefault(); var topo = Vizinhos(portas[1]).OfType<FamilyInstance>().FirstOrDefault();
            rec["anguloPe"] = pe == null ? -1 : Angulo(pe); rec["anguloTopo"] = topo == null ? -1 : Angulo(topo);
        }
    }

    // ------------------------------------------------------------------ montagem do cenário

    static double ProximoY() { _y += 14000; return _y; }

    static XYZ P(double xMm, double yMm, double zMm) { return new XYZ(X0 + xMm / Mm, yMm / Mm, _nivel.ProjectElevation + zMm / Mm); }

    // Ramal de esgoto DN 100 com a ventilação feita pelo Ventilar Ramal; a ponta é a livre do tubo final.
    static Cena ViaVentilar(double oxMm, double oyMm)
    {
        var queda = new XYZ(0, 0, 20 / Mm);
        var ramal = Tubo(_sanit.Id, _tipo, 100, P(oxMm, oyMm, -600), P(oxMm + 2000, oyMm, -600) - queda);
        var v = Invocar(_ventilar, _doc, ramal, ((LocationCurve)ramal.Location).Curve.Evaluate(0.5, true), _planta, _vent);
        var final = (Pipe)_doc.GetElement((ElementId)Campo(v, "Final"));
        var livre = Portas(final).First(p => !p.IsConnected); var outra = Portas(final).First(p => p.Id != livre.Id);
        var c = new Cena { Tubo = final, Ponta = livre.Origin, Presa = outra.Origin, Ox = oxMm, Oy = oyMm };
        return Orientar(c);
    }

    // Tubo de ventilação desenhado direto, com as duas pontas livres; a ponta é a de +u.
    static Cena Direto(double dnMm, double oyMm, double zPontaMm, double grausEmPlanta, double pct)
    {
        double rad = grausEmPlanta * Math.PI / 180;
        var u = new XYZ(Math.Cos(rad), Math.Sin(rad), 0);
        var ponta = P(2000, oyMm, zPontaMm);
        var presa = ponta - 2000 / Mm * u - new XYZ(0, 0, 2000 * pct / 100 / Mm);
        var c = new Cena { Ponta = ponta, Presa = presa, Ox = 0, Oy = oyMm };
        c.Tubo = Tubo(_vent, _tipo, dnMm, presa, ponta);
        return Orientar(c);
    }

    static Cena Orientar(Cena c)
    {
        var d = c.Ponta - c.Presa; double h = Math.Sqrt(d.X * d.X + d.Y * d.Y);
        c.U = new XYZ(d.X / h, d.Y / h, 0); c.V = new XYZ(-c.U.Y, c.U.X, 0); c.Pct = d.Z / h * 100;
        return c;
    }

    // Prumada vertical a a·u + b·v da ponta, de -0,5 m a +3 m do nível; com luvaMm > 0, em dois tubos unidos por luva.
    static Pipe Prumada(Cena c, double aMm, double bMm, double dnMm, PipeType tipo, ElementId sistema, double luvaMm)
    {
        var xy = c.Ponta + (aMm * c.U + bMm * c.V) / Mm;
        c.Eixo = new XYZ(xy.X, xy.Y, 0);
        Func<double, XYZ> pt = z => new XYZ(xy.X, xy.Y, _nivel.ProjectElevation + z / Mm);
        Pipe baixo;
        if (luvaMm <= 0) baixo = Tubo(sistema, tipo, dnMm, pt(-500), pt(3000));
        else
        {
            baixo = Tubo(sistema, tipo, dnMm, pt(-500), pt(luvaMm));
            var cima = Tubo(sistema, tipo, dnMm, pt(luvaMm), pt(3000));
            Tx(delegate { _doc.Create.NewUnionFitting(Ponta(baixo, pt(luvaMm)), Ponta(cima, pt(luvaMm))); });
        }
        c.Prumada = baixo;
        return baixo;
    }

    static Pipe Tubo(ElementId sistema, PipeType tipo, double dnMm, XYZ a, XYZ b)
    {
        Pipe p = null;
        Tx(delegate {
            p = Pipe.Create(_doc, sistema, tipo.Id, _nivel.Id, a, b);
            p.get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM).Set(dnMm / Mm);
        });
        return p;
    }

    // Apaga tudo o que sai do braço da junção ligada (o tubo clicado entra, sem seguir pela presa) e refaz o tubo:
    // a junção fica como espera livre, na prumada que já foi cortada.
    static void Esperar(Cena c, bool recriar)
    {
        var junta = JuncoesLigadas(c).FirstOrDefault();
        if (junta == null) throw new Exception("Não achei a junção ligada para virar espera.");
        var vistos = new HashSet<int>(Trechos(c).Select(p => p.Id.IntegerValue)); vistos.Add(junta.Id.IntegerValue);
        var fila = new Queue<Element>(); var apagar = new List<ElementId>();
        foreach (var e in Vizinhos(Portas(junta).First(p => !Axial(p)))) fila.Enqueue(e);
        while (fila.Count > 0)
        {
            var e = fila.Dequeue();
            if (!vistos.Add(e.Id.IntegerValue)) continue;
            apagar.Add(e.Id);
            if (e.Id.IntegerValue == c.Tubo.Id.IntegerValue) continue;
            foreach (var porta in Portas(e)) foreach (var v in Vizinhos(porta)) fila.Enqueue(v);
        }
        double dn = c.Tubo.Diameter * Mm; var tipo = (PipeType)_doc.GetElement(c.Tubo.GetTypeId());
        Tx(delegate { _doc.Delete(apagar); });
        if (recriar) c.Tubo = Tubo(_vent, tipo, dn, c.Presa, c.Ponta);
    }

    static List<FamilyInstance> JuncoesLigadas(Cena c)
    {
        var l = new List<FamilyInstance>();
        foreach (var p in Trechos(c))
            foreach (var porta in Portas(p))
                foreach (var f in Vizinhos(porta).OfType<FamilyInstance>())
                    if (Portas(f).Any(x => !Axial(x) && x.IsConnected) && !l.Any(x => x.Id.IntegerValue == f.Id.IntegerValue)) l.Add(f);
        return l;
    }

    // ------------------------------------------------------------------ leituras do modelo

    // Tubos verticais no eixo da prumada (a até 1 mm), de baixo para cima.
    // Pontas livres dos trechos da prumada antes da montagem: no corte a metade de baixo vira o elemento novo e leva a sua.
    static List<XYZ> PontasLivres(Cena c)
    {
        return Trechos(c).SelectMany(p => Portas(p)).Where(x => !x.IsConnected).Select(x => x.Origin).ToList();
    }

    static bool LivreNova(Connector porta, List<XYZ> pontasAntes)
    {
        return !porta.IsConnected && !pontasAntes.Any(q => q.DistanceTo(porta.Origin) * Mm <= 1);
    }

    static List<Pipe> Trechos(Cena c)
    {
        var min = new XYZ(c.Eixo.X - 20 / Mm, c.Eixo.Y - 20 / Mm, _nivel.ProjectElevation - 2000 / Mm);
        var max = new XYZ(c.Eixo.X + 20 / Mm, c.Eixo.Y + 20 / Mm, _nivel.ProjectElevation + 6000 / Mm);
        return new FilteredElementCollector(_doc).OfClass(typeof(Pipe)).WherePasses(new BoundingBoxIntersectsFilter(new Outline(min, max)))
            .Cast<Pipe>().Where(p => { var l = p.Location as LocationCurve; var ln = l == null ? null : l.Curve as Line;
                return ln != null && Math.Abs(ln.Direction.Z) >= 0.99 && DesvioXY(p, c.Eixo) <= 1; })
            .OrderBy(p => Math.Min(((LocationCurve)p.Location).Curve.GetEndPoint(0).Z, ((LocationCurve)p.Location).Curve.GetEndPoint(1).Z)).ToList();
    }

    static double DesvioXY(Pipe p, XYZ eixo)
    {
        var a = ((LocationCurve)p.Location).Curve.GetEndPoint(0);
        return Math.Sqrt((a.X - eixo.X) * (a.X - eixo.X) + (a.Y - eixo.Y) * (a.Y - eixo.Y)) * Mm;
    }

    static string DescreverTrecho(Pipe p)
    {
        var l = ((LocationCurve)p.Location).Curve;
        double z0 = Math.Min(l.GetEndPoint(0).Z, l.GetEndPoint(1).Z), z1 = Math.Max(l.GetEndPoint(0).Z, l.GetEndPoint(1).Z);
        return Math.Round((z0 - _nivel.ProjectElevation) * Mm, 1) + ".." + Math.Round((z1 - _nivel.ProjectElevation) * Mm, 1) + " DN" +
            Math.Round(p.Diameter * Mm, 1) + " " + _doc.GetElement(p.GetTypeId()).Name;
    }

    static string DescreverTubo(Cena c)
    {
        var l = ((LocationCurve)c.Tubo.Location).Curve;
        return Math.Round(l.GetEndPoint(0).X * Mm, 1) + "," + Math.Round(l.GetEndPoint(0).Y * Mm, 1) + "," + Math.Round(l.GetEndPoint(0).Z * Mm, 1) + " -> " +
            Math.Round(l.GetEndPoint(1).X * Mm, 1) + "," + Math.Round(l.GetEndPoint(1).Y * Mm, 1) + "," + Math.Round(l.GetEndPoint(1).Z * Mm, 1) +
            " DN" + Math.Round(c.Tubo.Diameter * Mm, 1) + " declividade " + Math.Round(c.Pct, 3) + "%";
    }

    // O que o Desfazer precisa devolver: os trechos da prumada (com os ids) e o tubo clicado.
    static List<string> Assinatura(Cena c)
    {
        var l = Trechos(c).Select(p => p.Id.IntegerValue + "|" + DescreverTrecho(p)).ToList();
        l.Add("tubo|" + c.Tubo.Id.IntegerValue + "|" + DescreverTubo(c));
        return l;
    }

    static int RedeId(Pipe p) { var s = p.MEPSystem; return s == null ? -1 : s.Id.IntegerValue; }

    static string SistemaNome(Pipe p)
    {
        var e = _doc.GetElement(p.get_Parameter(BuiltInParameter.RBS_PIPING_SYSTEM_TYPE_PARAM).AsElementId());
        return e == null ? "?" : e.Name;
    }

    // As redes (MEPSystem) da prumada, trecho a trecho, e a do tubo clicado; o sistema de cada um.
    static Dictionary<string, object> Redes(Cena c)
    {
        var d = new Dictionary<string, object>();
        d["prumada"] = Trechos(c).Select(p => RedeId(p)).ToArray();
        d["tubo"] = RedeId(c.Tubo);
        d["sistemaPrumada"] = SistemaNome(c.Prumada); d["sistemaTubo"] = SistemaNome(c.Tubo);
        return d;
    }

    // A leitura que o montador faz da prumada (LeituraPrumadaVentilacao.Ler), com as cotas acima do nível de ensaio.
    static List<object> Leitura(Pipe prumada)
    {
        var lista = new List<object>();
        object lida;
        try { lida = Invocar(_ler, prumada); }
        catch (Exception e) { lista.Add("recusa da leitura: " + e.Message); return lista; }
        foreach (var peca in (IEnumerable)Campo(lida, "Pecas"))
        {
            var t = peca.GetType(); var d = new Dictionary<string, object>();
            d["zMm"] = Math.Round((double)t.GetProperty("ZMm").GetValue(peca, null) - _nivel.ProjectElevation * Mm, 1);
            var boca = t.GetProperty("Boca").GetValue(peca, null);
            if (boca != null)
            {
                var bt = boca.GetType();
                d["boca"] = new[] { Math.Round((double)bt.GetProperty("X").GetValue(boca, null), 3), Math.Round((double)bt.GetProperty("Y").GetValue(boca, null), 3),
                    Math.Round((double)bt.GetProperty("Z").GetValue(boca, null), 3) };
                d["livre"] = t.GetProperty("BocaLivre").GetValue(peca, null); d["dnMm"] = t.GetProperty("DnBocaMm").GetValue(peca, null);
            }
            lista.Add(d);
        }
        return lista;
    }

    static Dictionary<string, object> Peca(FamilyInstance f, Cena c)
    {
        var d = new Dictionary<string, object>();
        var mf = f.MEPModel as MechanicalFitting;
        d["familia"] = f.Symbol.FamilyName; d["tipo"] = f.Symbol.Name; d["partType"] = mf == null ? "?" : mf.PartType.ToString();
        var ps = Portas(f); d["nPortas"] = ps.Length;
        var axiais = ps.Where(Axial).ToArray();
        if (axiais.Length > 0) d["cotaMm"] = Math.Round((axiais.Average(p => p.Origin.Z) - _nivel.ProjectElevation) * Mm, 1);
        if (ps.Length == 2) d["angulo"] = Angulo(f);
        var laterais = new List<object>();
        foreach (var p in ps.Where(x => !Axial(x)))
        {
            var b = p.CoordinateSystem.BasisZ; double h = Math.Sqrt(b.X * b.X + b.Y * b.Y);
            var l = new Dictionary<string, object>();
            l["livre"] = !p.IsConnected; l["dnMm"] = Math.Round(p.Radius * 2 * Mm, 1);
            if (h > 1e-6)
            {
                l["ladoU"] = Math.Round((b.X * c.U.X + b.Y * c.U.Y) / h, 3); l["ladoV"] = Math.Round((b.X * c.V.X + b.Y * c.V.Y) / h, 3);
            }
            l["abaixoDaHorizontalGraus"] = Math.Round(Math.Asin(Math.Max(-1, Math.Min(1, -b.Z))) * 180 / Math.PI, 2);
            // Na peça da prumada, a cota é a do ponto em que o eixo da boca encontra o eixo da prumada (o centro do Y),
            // como em LeituraPrumadaVentilacao; a média das axiais fica abaixo dele quando o braço desce.
            if (axiais.Length == 2 && h > 1e-6)
            {
                var o = p.Origin; double distH = Math.Sqrt((o.X - c.Eixo.X) * (o.X - c.Eixo.X) + (o.Y - c.Eixo.Y) * (o.Y - c.Eixo.Y));
                l["cotaMm"] = Math.Round((o.Z - distH / h * b.Z - _nivel.ProjectElevation) * Mm, 1);
                if (laterais.Count == 0) d["cotaMm"] = l["cotaMm"];
            }
            laterais.Add(l);
        }
        d["laterais"] = laterais;
        return d;
    }

    // Curvatura da peça de duas portas: 90° no joelho de 90°, 45° no de 45°, 0° na luva reta.
    static double Angulo(FamilyInstance f)
    {
        var ps = Portas(f);
        if (ps.Length != 2) return -1;
        return Math.Round(180 - ps[0].CoordinateSystem.BasisZ.AngleTo(ps[1].CoordinateSystem.BasisZ) * 180 / Math.PI, 3);
    }

    static Dictionary<string, object> Parametro(FamilyInstance f)
    {
        var d = new Dictionary<string, object>();
        d["instancia"] = Descrever(f.LookupParameter(LigacaoEmConexao)); d["tipo"] = Descrever(f.Symbol.LookupParameter(LigacaoEmConexao));
        return d;
    }

    static object Descrever(Parameter p)
    {
        if (p == null) return "ausente";
        var d = new Dictionary<string, object>();
        d["armazenamento"] = p.StorageType.ToString(); d["somenteLeitura"] = p.IsReadOnly; d["dado"] = p.Definition.GetDataType().TypeId;
        d["valor"] = p.StorageType == StorageType.Integer ? (object)p.AsInteger() : p.AsValueString();
        return d;
    }

    static string[] Regras(PipeType tipo)
    {
        var m = tipo.RoutingPreferenceManager; var lista = new List<string>();
        for (int i = 0; i < m.GetNumberOfRules(Juncoes); i++)
            using (var regra = m.GetRule(Juncoes, i)) { var s = _doc.GetElement(regra.MEPPartId) as FamilySymbol; lista.Add(s == null ? "?" : s.FamilyName + " : " + s.Name); }
        return lista.ToArray();
    }

    // ------------------------------------------------------------------ apoio

    static Type Tipo(Assembly[] builds, string nome)
    {
        return builds.Select(a => a.GetType(Ns + nome)).First(t => t != null);
    }

    static object Invocar(MethodInfo m, params object[] a)
    {
        try { return m.Invoke(null, a); }
        catch (TargetInvocationException e) { throw e.InnerException; }
    }

    static object Campo(object o, string nome)
    {
        return o.GetType().GetField(nome, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(o);
    }

    static void Ver(Dictionary<string, object> caso, string texto, bool ok) { ((List<string>)caso["verificacoes"]).Add((ok ? "OK: " : "FALHA: ") + texto); }
    static void Info(Dictionary<string, object> caso, string texto) { ((List<string>)caso["verificacoes"]).Add("INFO: " + texto); }

    static bool Montou(Dictionary<string, object> rec) { return rec.ContainsKey("montou") && (bool)rec["montou"]; }
    static Dictionary<string, object> Dic(Dictionary<string, object> d, string k) { return d != null && d.ContainsKey(k) ? (Dictionary<string, object>)d[k] : null; }
    static double Num(Dictionary<string, object> d, string k)
    {
        object o;
        return d != null && d.TryGetValue(k, out o) && o != null ? Convert.ToDouble(o) : -999;
    }
    static string Texto(Dictionary<string, object> d, string k)
    {
        object o;
        return d != null && d.TryGetValue(k, out o) && o != null ? o.ToString() : "";
    }

    static PipeType TipoDeEsgoto()
    {
        var tipo = new FilteredElementCollector(_doc).OfClass(typeof(Pipe)).Cast<Pipe>()
            .Where(p => { var s = _doc.GetElement(p.get_Parameter(BuiltInParameter.RBS_PIPING_SYSTEM_TYPE_PARAM).AsElementId()) as PipingSystemType;
                return s != null && s.SystemClassification == MEPSystemClassification.Sanitary; })
            .GroupBy(p => p.GetTypeId().IntegerValue).OrderByDescending(gp => gp.Count()).Select(gp => gp.Key).FirstOrDefault();
        if (tipo == 0) throw new Exception("A cópia não tem tubos de esgoto para indicar o tipo.");
        return (PipeType)_doc.GetElement(new ElementId(tipo));
    }

    static PipingSystemType[] Sistemas(MEPSystemClassification classe)
    {
        return new FilteredElementCollector(_doc).OfClass(typeof(PipingSystemType)).Cast<PipingSystemType>().Where(s => s.SystemClassification == classe).ToArray();
    }

    static void Tx(Action a)
    {
        using (var t = new Transaction(_doc, "Sonda")) { t.Start(); a(); t.Commit(); }
    }

    static bool Axial(Connector c) { return Math.Abs(c.CoordinateSystem.BasisZ.Z) >= VerticalZ; }

    static Connector[] Portas(Element e)
    {
        var p = e as Pipe; var f = e as FamilyInstance;
        ConnectorManager m = p != null ? p.ConnectorManager : (f != null && f.MEPModel != null ? f.MEPModel.ConnectorManager : null);
        if (m == null) return new Connector[0];
        return m.Connectors.Cast<Connector>().Where(c => c.Domain == Domain.DomainPiping && c.ConnectorType == ConnectorType.End).ToArray();
    }

    static List<Element> Vizinhos(Connector porta)
    {
        var l = new List<Element>();
        if (!porta.IsConnected) return l;
        foreach (Connector o in porta.AllRefs)
            if (o.Owner.Id.IntegerValue != porta.Owner.Id.IntegerValue && o.ConnectorType == ConnectorType.End && porta.IsConnectedTo(o)) l.Add(o.Owner);
        return l;
    }

    static Connector Ponta(Pipe p, XYZ ponto) { return Portas(p).OrderBy(c => c.Origin.DistanceTo(ponto)).First(); }
    static HashSet<int> Ids(Document d) { return new HashSet<int>(new FilteredElementCollector(d).WhereElementIsNotElementType().ToElementIds().Select(i => i.IntegerValue)); }
    static int Total(Document d) { return new FilteredElementCollector(d).WhereElementIsNotElementType().GetElementCount(); }
}
