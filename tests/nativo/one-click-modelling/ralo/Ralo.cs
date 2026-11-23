using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.DB.Structure;
using Autodesk.Revit.UI;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria;

internal static partial class Bancada
{
    static string CriarChuveiroDeEnsaio(UIApplication app, string template, string pasta)
    {
        string arquivo = Path.Combine(pasta, "Chuveiro QA de alimentacao fria.rfa");
        if (File.Exists(arquivo)) return arquivo;
        var familia = app.Application.NewFamilyDocument(template);
        Exigir(familia != null, "Não foi possível abrir o template de peça hidrossanitária.");
        try
        {
            using (var tx = new Transaction(familia, "Criar corpo e alimentação do chuveiro de ensaio"))
            {
                tx.Start();
                var cantos = new[] { new XYZ(-0.13, -0.1, 0), new XYZ(0.13, -0.1, 0),
                    new XYZ(0.13, 0.1, 0), new XYZ(-0.13, 0.1, 0) };
                var contorno = new CurveArray();
                for (int i = 0; i < cantos.Length; i++)
                    contorno.Append(Line.CreateBound(cantos[i], cantos[(i + 1) % cantos.Length]));
                var perfis = new CurveArrArray();
                perfis.Append(contorno);
                var plano = SketchPlane.Create(familia, Plane.CreateByNormalAndOrigin(XYZ.BasisZ, XYZ.Zero));
                var corpo = familia.FamilyCreate.NewExtrusion(true, perfis, plano, 0.22);
                familia.Regenerate();
                using (var op = new Options { ComputeReferences = true })
                {
                    var face = corpo.get_Geometry(op).OfType<Solid>().SelectMany(s => s.Faces.Cast<Face>())
                        .OfType<PlanarFace>().First(f => f.FaceNormal.Y < -0.99);
                    var porta = ConnectorElement.CreatePipeConnector(familia, PipeSystemType.DomesticColdWater, face.Reference);
                    Exigir(porta != null, "Falta o conector físico de água fria na referência de chuveiro.");
                }
                if (familia.FamilyManager.CurrentType == null) familia.FamilyManager.NewType("Alimentação fria QA");
                Exigir(tx.Commit() == TransactionStatus.Committed, "Falha ao preparar a família de chuveiro.");
            }
            familia.SaveAs(arquivo);
            return arquivo;
        }
        finally { familia.Close(false); }
    }

    static FamilySymbol CarregarSimbolo(Document doc, string caminho, string nomeDoTipo)
    {
        Family familia;
        if (!doc.LoadFamily(caminho, out familia))
            familia = new FilteredElementCollector(doc).OfClass(typeof(Family)).Cast<Family>()
                .FirstOrDefault(f => f.Name == Path.GetFileNameWithoutExtension(caminho));
        Exigir(familia != null, "O Revit não carregou " + caminho);
        var simbolos = familia.GetFamilySymbolIds().Select(id => (FamilySymbol)doc.GetElement(id)).ToList();
        var simbolo = nomeDoTipo == null ? simbolos.OrderBy(f => f.Name, StringComparer.Ordinal).FirstOrDefault()
            : simbolos.FirstOrDefault(f => f.Name.Contains(nomeDoTipo));
        Exigir(simbolo != null, "O catálogo deve conter o ralo de 100 cm.");
        if (!simbolo.IsActive) { simbolo.Activate(); doc.Regenerate(); }
        return simbolo;
    }

    static FamilyInstance InstanciarNoPonto(Document doc, FamilySymbol simbolo, Level nivel, XYZ ponto)
    {
        var peca = doc.Create.NewFamilyInstance(ponto, simbolo, nivel, StructuralType.NonStructural);
        doc.Regenerate();
        var delta = ponto - ((LocationPoint)peca.Location).Point;
        if (delta.GetLength() > 1e-7) { ElementTransformUtils.MoveElement(doc, peca.Id, delta); doc.Regenerate(); }
        Exigir(((LocationPoint)peca.Location).Point.DistanceTo(ponto) < 1e-5, "A cota de inserção da peça diverge da bancada.");
        return peca;
    }

    static object PrepararRalo(UIApplication app, Dictionary<string, object> dados, Assembly produto, string pasta)
    {
        var recursos = File.ReadAllLines(Path.Combine(pasta, "recursos-ralo.txt"));
        Exigir(recursos.Length == 2 && recursos.All(File.Exists), "Informe o arquivo RFA do ralo e o template RFT do chuveiro.");
        string caminhoRalo = recursos[0];
        string chuveiro = CriarChuveiroDeEnsaio(app, recursos[1], pasta);
        var doc = app.ActiveUIDocument.Document;
        var vaso = doc.GetElement(new ElementId(14207197)) as FamilyInstance;
        Exigir(vaso != null, "A bacia de referência não está na cópia de QA do Urbitá.");
        var nivel = (Level)doc.GetElement(vaso.LevelId);
        var centro = CentroLivre(doc, Saida(vaso).Origin);
        var piso = new XYZ(centro.X, centro.Y, nivel.ProjectElevation);
        var cantos = new[] { new XYZ(-8,-8,0), new XYZ(8,-8,0), new XYZ(8,8,0), new XYZ(-8,8,0) }
            .Select(v => piso + v).ToArray();
        var ids = new List<ElementId>();
        var paredes = new List<ElementId>();
        string metodo = "Quatro paredes físicas";
        object registro;

        using (var grupo = new TransactionGroup(doc, "QA One Click · ralo linear em frente ao chuveiro"))
        {
            Exigir(grupo.Start() == TransactionStatus.Started, "Transação de QA indisponível.");
            try
            {
                using (var tx = new Transaction(doc, "Colocar paredes, ralo de catálogo, chuveiro e cópia de bacia"))
                {
                    tx.Start();
                    var tipo = new FilteredElementCollector(doc).OfClass(typeof(WallType)).Cast<WallType>().First(w => w.Kind == WallKind.Basic);
                    for (int i = 0; i < cantos.Length; i++)
                        paredes.Add(Wall.Create(doc, Line.CreateBound(cantos[i], cantos[(i + 1) % cantos.Length]), tipo.Id, nivel.Id, 10, 0, false, false).Id);
                    var ralo = InstanciarNoPonto(doc, CarregarSimbolo(doc, caminhoRalo, "100 cm"), nivel, piso + new XYZ(-2,-2,0));
                    ids.Add(ralo.Id);
                    var centroRalo = ((LocationPoint)ralo.Location).Point;
                    ElementTransformUtils.RotateElement(doc, ralo.Id, Line.CreateBound(centroRalo, centroRalo + XYZ.BasisZ), 0.61);
                    var ducha = InstanciarNoPonto(doc, CarregarSimbolo(doc, chuveiro, null), nivel, piso + new XYZ(0,-8 + tipo.Width/2 + 0.45,6));
                    ids.Add(ducha.Id);
                    var frente = ducha.FacingOrientation;
                    double giro = Math.Atan2(frente.X, frente.Y);
                    var centroDucha = ((LocationPoint)ducha.Location).Point;
                    if (Math.Abs(giro) > 0.001)
                        ElementTransformUtils.RotateElement(doc, ducha.Id, Line.CreateBound(centroDucha, centroDucha + XYZ.BasisZ), giro);
                    ids.Add(ElementTransformUtils.CopyElement(doc, vaso.Id, piso + new XYZ(4,1,0.5) - Saida(vaso).Origin)
                        .Single(id => doc.GetElement(id).GetTypeId() == vaso.GetTypeId()));
                    Exigir(tx.Commit() == TransactionStatus.Committed, "O Revit recusou a bancada.");
                }

                bool confirmou = false;
                BocaRaloCatalogo escolhida = null;
                var opcoesBoca = new List<object>();
                Func<string, TipoPecaSanitaria[], TipoPecaSanitaria> confirmar = (rotulo, opcoes) =>
                {
                    Exigir(rotulo.Contains(ids[0].IntegerValue.ToString()) && opcoes.Contains(TipoPecaSanitaria.RaloSifonado),
                        "O comando deve pedir a confirmação do uso do ralo de catálogo.");
                    confirmou = true;
                    return TipoPecaSanitaria.RaloSifonado;
                };
                Func<string, BocaRaloCatalogo[], int> escolher = (rotulo, bocas) =>
                {
                    opcoesBoca.Clear();
                    opcoesBoca.AddRange(bocas.Select(b => new { b.IdConector, b.DnMm, posicao = Coord(b.PosicaoLocalMm), eixo = Coord(b.DirecaoLocal) }));
                    int inferior = Array.FindIndex(bocas, b => b.DirecaoLocal.Z < -0.9);
                    Exigir(inferior >= 0 && bocas.Count(b => b.DirecaoLocal.Z < -0.9) == 1, "A bancada exige uma única boca física inferior.");
                    escolhida = bocas[inferior];
                    return inferior;
                };
                var selecao = ColetorPecasSanitarias.LerSelecaoComBocas(doc, ids, confirmar, escolher);
                if (selecao.Contexto.Ambientes.Count != 1 || selecao.Contexto.Ambientes[0].Paredes.Count < 4)
                {
                    using (var tx = new Transaction(doc, "Delimitar banheiro nas quatro paredes de ensaio"))
                    {
                        tx.Start();
                        var room = doc.Create.NewRoom(nivel, new UV(piso.X, piso.Y));
                        Exigir(room != null, "Falha ao criar Room.");
                        room.Name = "Banheiro QA";
                        Exigir(tx.Commit() == TransactionStatus.Committed, "O Revit recusou o Room da bancada.");
                    }
                    selecao = ColetorPecasSanitarias.LerSelecaoComBocas(doc, ids, confirmar, escolher);
                    metodo = "Room e quatro paredes físicas";
                }
                var recinto = selecao.Contexto.Ambientes.SingleOrDefault();
                Exigir(recinto != null && paredes.All(id => recinto.Paredes.Any(w => w.Id == id.IntegerValue)),
                    "A bancada não identificou as quatro paredes. " + selecao.Contexto.Motivo);
                int idDucha = ids[1].IntegerValue, idRalo = ids[0].IntegerValue;
                Exigir(confirmou && escolhida != null && selecao.Descargas.Count == 2 && selecao.Descargas.All(p => p.Id != idDucha) &&
                    selecao.Contexto.Geometrias.Any(g => g.Id == idDucha && g.Selecionada && g.Fixa && g.Tipo == TipoPecaSanitaria.Chuveiro),
                    "O chuveiro de alimentação deve servir apenas de referência.");
                var destinos = produto.GetType("TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria.DestinosVentilacao", true);
                var alternativas = (IReadOnlyList<ImplantacaoSanitaria>)destinos.GetMethods(Stat).Single(m => m.Name == "NoModelo" && m.GetParameters().Length == 3)
                    .Invoke(null, new object[] { doc, selecao.Descargas, selecao.Contexto });
                var proposta = alternativas.FirstOrDefault(o => o.Nome.Contains("parede oposta"));
                Exigir(proposta != null, "O comando não gerou a parede oposta. " + String.Join(" | ", alternativas[0].Pendencias));
                var pos = proposta.Posicoes.Single(t => t.Id == idRalo);
                var anterior = selecao.Descargas.Single(t => t.Id == idRalo);
                var final = proposta.Pecas.Single(t => t.Id == idRalo);
                var eixoLocal = selecao.Contexto.Geometrias.Single(t => t.Id == idRalo).EixoLongitudinal.Value;
                double rad = pos.RotacaoGraus * Math.PI / 180;
                var eixo = new Ponto(Math.Cos(rad)*eixoLocal.X - Math.Sin(rad)*eixoLocal.Y, Math.Sin(rad)*eixoLocal.X + Math.Cos(rad)*eixoLocal.Y, 0);
                var oposta = recinto.Paredes.First(w => w.Id == paredes[2].IntegerValue);
                double folga = oposta.InicioMm.Y - pos.ContornoPropostoMm.Max(v => v.Y);
                Exigir(pos.Movida && Math.Abs(pos.RotacaoGraus) > 1 && Math.Abs(eixo.X) > 0.999 && Math.Abs(folga - 30) < 1 &&
                    Math.Abs(anterior.SaidaMm.Z - final.SaidaMm.Z) < 1e-6, "O eixo, a cota ou a folga à parede oposta divergem.");
                var partida = proposta.Rede.Trechos.FirstOrDefault(t => t.PecaId == idRalo && t.Tipo == TipoTrechoSanitario.Esgoto && t.InicioMm.Equals(final.SaidaMm));
                Exigir(partida != null, "O traçado deve partir da boca de descarga deslocada.");
                dados["opcoes"] = alternativas;
                registro = new { metodo, opcoes = alternativas.Count, nome = proposta.Nome, indice = alternativas.ToList().IndexOf(proposta),
                    familiaRalo = Path.GetFileName(caminhoRalo), tipoRalo = ((FamilyInstance)doc.GetElement(ids[0])).Symbol.Name,
                    chuveiroDeEnsaio = Path.GetFileName(chuveiro), ids = ids.Select(id => id.IntegerValue).ToArray(), descargas = selecao.Descargas.Count,
                    bocas = opcoesBoca, boca = escolhida.IdConector, dn = escolhida.DnMm, hipotese = "Ralo sifonado adotado na bancada de QA. Conferir o desconector no produto especificado.",
                    centro = Coord(pos.CentroPropostoMm), original = Coord(pos.CentroOriginalMm), rotacaoGraus = pos.RotacaoGraus,
                    eixoOriginal = Coord(eixoLocal), eixoFinal = Coord(eixo), paredeOposta = oposta.Id, folgaMm = folga,
                    saidaOriginal = Coord(anterior.SaidaMm), saidaProposta = Coord(final.SaidaMm), partidaDaRede = Coord(partida.InicioMm), trechos = proposta.Rede.Trechos.Count };
            }
            finally { Exigir(grupo.RollBack() == TransactionStatus.RolledBack, "O grupo de QA deve desfazer a bancada."); }
        }
        Exigir(paredes.Concat(ids).All(id => doc.GetElement(id) == null) && Contar(doc) == (int)dados["quantidade"] &&
            doc.IsModified == (bool)dados["mod"], "O arquivo de QA mudou após o teste.");
        return registro;
    }
}
