using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria;

internal static partial class Bancada
{
    sealed class FalhasDaBancada : IFailuresPreprocessor
    {
        internal readonly List<string> Itens = new List<string>();
        public FailureProcessingResult PreprocessFailures(FailuresAccessor acesso)
        {
            bool reverter = false;
            foreach (var m in acesso.GetFailureMessages())
            {
                var grau = m.GetSeverity();
                var ids = String.Join(",", m.GetFailingElementIds().Select(id => id.IntegerValue));
                Itens.Add(grau + " " + m.GetFailureDefinitionId().Guid + " [" + ids + "] " + m.GetDescriptionText());
                if (grau == FailureSeverity.Warning) acesso.DeleteWarning(m);
                else reverter = true;
            }
            return reverter ? FailureProcessingResult.ProceedWithRollBack : FailureProcessingResult.Continue;
        }
    }

    static void FinalizarEnsaio(Transaction tx, Dictionary<string, object> dados)
    {
        var registro = new FalhasDaBancada();
        using (var op = tx.GetFailureHandlingOptions())
            tx.SetFailureHandlingOptions(op.SetFailuresPreprocessor(registro).SetClearAfterRollback(true));
        var estado = tx.Commit();
        if (registro.Itens.Count > 0) File.AppendAllLines(Path.Combine((string)dados["pasta"], "falhas-bancada.txt"),
            new[] { DateTime.UtcNow.ToString("o") + " " + tx.GetName() + " " + estado }.Concat(registro.Itens));
        Exigir(estado == TransactionStatus.Committed, tx.GetName() + ": " + estado + ". " + String.Join(" | ", registro.Itens));
    }

    static Connector PortaDaBacia(FamilyInstance peca)
    {
        var portas = peca.MEPModel == null || peca.MEPModel.ConnectorManager == null ? new Connector[0] :
            peca.MEPModel.ConnectorManager.Connectors.Cast<Connector>().Where(c => c.ConnectorType == ConnectorType.End &&
                c.Domain == Domain.DomainPiping && c.Shape == ConnectorProfileType.Round && c.Radius * 609.6 >= 75).ToArray();
        Exigir(portas.Length == 1, "A bacia de catálogo precisa de uma única boca física DN 75 ou superior.");
        return portas[0];
    }

    static bool PrecisaDeRoom(SelecaoImplantacao selecao, IEnumerable<ElementId> ids)
    {
        var ambientes = selecao.Contexto.Ambientes;
        return ambientes.Count != 1 || ambientes[0].Paredes.Count < 4 ||
            ids.Any(id => !selecao.Contexto.Geometrias.Any(g => g.Id == id.IntegerValue && g.AmbienteId == ambientes[0].Id));
    }

    static void ConferirRecinto(Document doc, SelecaoImplantacao selecao, IEnumerable<ElementId> ids, string recinto)
    {
        foreach (var id in ids)
        {
            var g = selecao.Contexto.Geometrias.Single(p => p.Id == id.IntegerValue);
            var f = (FamilyInstance)doc.GetElement(id);
            var host = f.Host;
            Exigir(g.AmbienteId == recinto, "A peça " + id + " (" + f.Symbol.FamilyName + ") ficou fora do recinto " +
                recinto + ". LevelId=" + f.LevelId + "; hospedeiro=" + (host == null ? "ausente" : host.GetType().Name +
                " " + host.Id + ", nível " + host.LevelId) + "; ambiente atribuído=" + g.AmbienteId + ". " + selecao.Contexto.Motivo);
        }
    }

    static string AssinaturaFontes(Document doc, bool ralo)
    {
        var resultado = new List<string>();
        var ids = ralo ? new[] { 14207197 } : new[] { 14207197, 14129775 };
        foreach (int id in ids)
        {
            var original = doc.GetElement(new ElementId(id)) as FamilyInstance;
            Exigir(original != null, "A peça original está ausente: " + id);
            var tr = original.GetTransform();
            resultado.Add(original.UniqueId);
            resultado.Add(original.GetTypeId().IntegerValue.ToString(CultureInfo.InvariantCulture));
            foreach (var v in new[] { tr.Origin, tr.BasisX, tr.BasisY, tr.BasisZ })
                resultado.Add(String.Format(CultureInfo.InvariantCulture, "{0:R}/{1:R}/{2:R}", v.X, v.Y, v.Z));
            foreach (var c in original.MEPModel.ConnectorManager.Connectors.Cast<Connector>()
                .Where(c => c.ConnectorType == ConnectorType.End).OrderBy(c => c.Id))
            {
                var ligacoes = c.AllRefs.Cast<Connector>().Where(r => r.Owner.Id != original.Id && r.ConnectorType == ConnectorType.End)
                    .Select(r => r.Owner.UniqueId + "/" + r.Id).OrderBy(k => k, StringComparer.Ordinal);
                resultado.Add(c.Id + "=" + String.Join(",", ligacoes));
            }
        }
        return String.Join("|", resultado);
    }

    static ElementId ColocarBacia(Document doc, Dictionary<string, object> dados, FamilyInstance original, Level nivel, XYZ destinoSaida, Wall parede)
    {
        string manifesto = Path.Combine((string)dados["pasta"], "bacia.txt");
        if (!File.Exists(manifesto))
            return ElementTransformUtils.CopyElement(doc, original.Id, destinoSaida - Saida(original).Origin)
                .Single(id => doc.GetElement(id).GetTypeId() == original.GetTypeId());

        string[] catalogo = File.ReadAllLines(manifesto);
        bool naParede = catalogo[1] == "parede";
        var simbolo = CarregarSimbolo(doc, catalogo[0], null);
        FamilyInstance peca;
        Floor piso = null;
        if (naParede)
        {
            Exigir(simbolo.Family.FamilyPlacementType == FamilyPlacementType.WorkPlaneBased,
                "O ensaio na parede exige família hospedada por face.");
            doc.Regenerate();
            var laterais = HostObjectUtils.GetSideFaces(parede, ShellLayerType.Interior)
                .Concat(HostObjectUtils.GetSideFaces(parede, ShellLayerType.Exterior));
            var lado = laterais.Select(r => new { referencia = r, face = (PlanarFace)parede.GetGeometryObjectFromReference(r) })
                .Single(l => l.face.FaceNormal.Y < -0.99);
            string idFace = lado.referencia.ConvertToStableRepresentation(doc);
            var ponto = lado.face.Project(new XYZ(destinoSaida.X, destinoSaida.Y, nivel.ProjectElevation + 2)).XYZPoint;
            var normal = lado.face.FaceNormal;
            XYZ referencia, afastamento;
            using (var amostra = new SubTransaction(doc))
            {
                amostra.Start();
                var provisoria = doc.Create.NewFamilyInstance(lado.referencia, ponto, XYZ.BasisX, simbolo);
                doc.Regenerate();
                var boca = PortaDaBacia(provisoria);
                var eixo = boca.CoordinateSystem.BasisZ.Normalize();
                Exigir(Math.Abs(normal.DotProduct(eixo)) < 0.01, "A descarga é perpendicular à parede: " + eixo);
                double angulo = Math.Atan2(normal.DotProduct(eixo.CrossProduct(-XYZ.BasisZ)), eixo.DotProduct(-XYZ.BasisZ));
                var giro = Transform.CreateRotation(normal, angulo);
                referencia = giro.OfVector(XYZ.BasisX);
                afastamento = giro.OfVector(boca.Origin - ponto);
                Exigir(amostra.RollBack() == TransactionStatus.RolledBack, "A amostra de orientação ficou no modelo.");
            }
            double altura = Math.Max(destinoSaida.Z - afastamento.Z, nivel.ProjectElevation + 0.1);
            var insercao = new XYZ(destinoSaida.X - afastamento.X, ponto.Y, altura);
            var referenciaFinal = Reference.ParseFromStableRepresentation(doc, idFace);
            var faceFinal = (PlanarFace)parede.GetGeometryObjectFromReference(referenciaFinal);
            var rel = insercao - faceFinal.Origin;
            var uv = new UV(rel.DotProduct(faceFinal.XVector), rel.DotProduct(faceFinal.YVector));
            Exigir(faceFinal.IsInside(uv), "A origem prevista para a bacia ficou fora da superfície da parede: " + insercao);
            destinoSaida = new XYZ(destinoSaida.X, destinoSaida.Y, insercao.Z + afastamento.Z);
            peca = doc.Create.NewFamilyInstance(referenciaFinal, insercao, referencia, simbolo);
            doc.Regenerate();
        }
        else if (simbolo.Family.FamilyPlacementType == FamilyPlacementType.WorkPlaneBased)
        {
            var tipoPiso = new FilteredElementCollector(doc).OfClass(typeof(FloorType)).Cast<FloorType>().First(f => !f.IsFoundationSlab);
            var cantos = new[] { new XYZ(-6,-6,0), new XYZ(6,-6,0), new XYZ(6,6,0), new XYZ(-6,6,0) }
                .Select(v => new XYZ(destinoSaida.X, destinoSaida.Y, nivel.ProjectElevation) + v).ToArray();
            var contorno = new CurveLoop();
            for (int i = 0; i < cantos.Length; i++) contorno.Append(Line.CreateBound(cantos[i], cantos[(i + 1) % cantos.Length]));
            piso = Floor.Create(doc, new[] { contorno }, tipoPiso.Id, nivel.Id);
            piso.get_Parameter(BuiltInParameter.FLOOR_HEIGHTABOVELEVEL_PARAM).Set(destinoSaida.Z - nivel.ProjectElevation);
            doc.Regenerate();
            var referencia = HostObjectUtils.GetTopFaces(piso).First();
            var face = (Face)piso.GetGeometryObjectFromReference(referencia);
            peca = doc.Create.NewFamilyInstance(referencia, face.Project(destinoSaida).XYZPoint, XYZ.BasisX, simbolo);
            doc.Regenerate();
        }
        else peca = InstanciarNoPonto(doc, simbolo, nivel, destinoSaida);
        // A entrada da bancada exige uma única boca de descarga física no DN típico da bacia.
        // O coletor de produto faz a classificação sanitária e valida o atendimento hidráulico.
        var porta = PortaDaBacia(peca);
        int portaId = porta.Id;
        if (naParede)
        {
            // A distância à parede é a da própria RFA. A bancada controla a cota e a posição ao longo da face.
            destinoSaida = new XYZ(destinoSaida.X, porta.Origin.Y, destinoSaida.Z);
        }
        var delta = destinoSaida - porta.Origin;
        if (piso != null)
        {
            var cota = piso.get_Parameter(BuiltInParameter.FLOOR_HEIGHTABOVELEVEL_PARAM);
            if (Math.Abs(delta.Z) > 1e-7) cota.Set(cota.AsDouble() + delta.Z);
            delta = new XYZ(delta.X, delta.Y, 0);
        }
        if (!naParede && delta.GetLength() > 1e-7) ElementTransformUtils.MoveElement(doc, peca.Id, delta);
        doc.Regenerate();
        var portaFinal = peca.MEPModel.ConnectorManager.Lookup(portaId);
        Exigir(portaFinal.Origin.DistanceTo(destinoSaida) < 1e-5, "A boca da bacia não atingiu a posição da bancada.");
        Exigir(!naParede || portaFinal.CoordinateSystem.BasisZ.Z < -0.99, "O eixo da saída deve apontar para o piso.");
        var direcao = portaFinal.CoordinateSystem.BasisZ;
        var pos = ((LocationPoint)peca.Location).Point;
        var frente = peca.FacingOrientation;
        dados["baciaCatalogo"] = new { familia = simbolo.FamilyName, tipo = simbolo.Name, apoio = catalogo[1], hospedeiro = peca.Host == null ? null : peca.Host.GetType().Name,
            origemInstanciaPes = new[] {pos.X, pos.Y, pos.Z}, nivelPes = nivel.ProjectElevation, facingOrientation = new[] {frente.X, frente.Y, frente.Z},
            saidaPes = new[] { portaFinal.Origin.X, portaFinal.Origin.Y, portaFinal.Origin.Z }, eixoSaida = new[] { direcao.X, direcao.Y, direcao.Z } };
        return peca.Id;
    }

    static void CapturarFamilias(UIDocument ui, Assembly produto, Dictionary<string, object> dados, IReadOnlyList<ImplantacaoSanitaria> opcoes)
    {
        var doc = ui.Document;
        var inicial = opcoes.First();
        Exigir(inicial.Existente, "A referência nativa requer a implantação inicial.");
        var ids = inicial.Posicoes.Select(p => p.Id).Where(id => id > 0 && doc.GetElement(new ElementId(id)) is FamilyInstance).ToArray();
        var obrigatorias = new HashSet<int>(inicial.Pecas.Select(p => p.Id));
        var capturar = produto.GetType("TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria.GeometriaVisualFamilia", true).GetMethod("Capturar", Stat);
        var porVista = new Dictionary<int, object>();
        var resumo = new List<object>();
        foreach (var vista in new[] { ui.ActiveGraphicalView, (View)doc.GetElement((ElementId)dados["alvo3d"]) })
        {
            object fotografia = capturar.Invoke(null, new object[] { doc, vista, ids });
            var legiveis = new HashSet<int>();
            foreach (var item in (IEnumerable)fotografia)
            {
                int id = (int)Prop(item, "Key");
                var corpo = Prop(item, "Value");
                var f = (FamilyInstance)doc.GetElement(new ElementId(id));
                var vertices = ((IEnumerable)Prop(corpo, "Faces")).Cast<XYZ>().ToArray();
                var linhas = ((IEnumerable)Prop(corpo, "Arestas")).Cast<XYZ>().ToArray();
                var pontos = vertices.Concat(linhas).ToArray();
                int faces = vertices.Length / 3, arestas = linhas.Length / 2;
                Exigir(pontos.Length > 0, "O catálogo de desenhos contém uma peça vazia: " + id);
                var inferior = new XYZ(pontos.Min(p => p.X), pontos.Min(p => p.Y), pontos.Min(p => p.Z));
                var superior = new XYZ(pontos.Max(p => p.X), pontos.Max(p => p.Y), pontos.Max(p => p.Z));
                var centro = (inferior + superior) * 0.5;
                var caixa = f.get_BoundingBox(null);
                var meio = caixa.Transform.OfPoint((caixa.Min + caixa.Max) * 0.5);
                double erroXY = new XYZ(meio.X - centro.X, meio.Y - centro.Y, 0).GetLength();
                Exigir(erroXY < Math.Max(1.5, caixa.Min.DistanceTo(caixa.Max)),
                    "Os pontos de " + f.Symbol.Family.Name + " estão fora das coordenadas de modelo na vista " + vista.Name +
                    ". Centro gráfico " + centro + ", centro da família " + meio + ".");
                if (faces > 0 || arestas > 0) legiveis.Add(id);
                var curvas = corpo.GetType().GetProperty("TrechosCurvosRefinados", Inst);
                var circulos = corpo.GetType().GetProperty("SimbolosCircularesCompletos", Inst);
                resumo.Add(new { vista = vista.Name, vistaId = vista.Id.IntegerValue, id, familia = f.Symbol.Family.Name,
                    tipo = f.Symbol.Name, origem = Convert.ToString(Prop(corpo, "Origem")), triangulos = faces, segmentos = arestas,
                    trechosCurvosRefinados = curvas == null ? null : curvas.GetValue(corpo, null),
                    simbolosCircularesCompletos = circulos == null ? null : circulos.GetValue(corpo, null),
                    minPes = new[] {inferior.X, inferior.Y, inferior.Z}, maxPes = new[] {superior.X, superior.Y, superior.Z},
                    centroFamiliaPes = new[] {meio.X, meio.Y, meio.Z}, desvioCentroXYmm = 304.8 * erroXY });
            }
            Exigir(obrigatorias.IsSubsetOf(legiveis), "Captura de família sem desenho na vista " + vista.Name +
                ": " + String.Join(", ", obrigatorias.Except(legiveis)) + ".");
            porVista.Add(vista.Id.IntegerValue, fotografia);
        }
        dados["familiasPorVista"] = porVista;
        dados["geometria"] = resumo;
        dados["opcoes"] = opcoes;
        dados["pastaImagens"] = Directory.CreateDirectory(Path.Combine((string)dados["pasta"], "imagens",
            DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff", CultureInfo.InvariantCulture))).FullName;
        if (File.Exists(Path.Combine((string)dados["pasta"], "medir-zoom.txt")))
            dados["comparacaoZoom"] = CompararZoom(ui, dados, inicial, ids, capturar);
        dados["nativas"] = ExportarFamilias(ui, dados, inicial, "nativa-planta");
    }

    static object CompararZoom(UIDocument ui, Dictionary<string, object> dados, ImplantacaoSanitaria inicial, int[] ids, MethodInfo capturar)
    {
        var vista = ui.ActiveGraphicalView;
        var camera = UIView(ui).GetZoomCorners().ToArray();
        int id = inicial.Pecas.Single(p => p.Tipo == TipoPecaSanitaria.Bacia).Id;
        var pos = inicial.Posicoes.Single(p => p.Id == id);
        var vertices = VerticesDaFamilia(ui, dados, pos);
        var centro = Pe(pos.CentroOriginalMm);
        var medicoes = new List<object>();
        try
        {
            foreach (bool aproximar in new[] { false, true })
            {
                if (aproximar) Enquadrar(ui, vertices, 0.3);
                else Enquadrar(ui, new[] {centro}, 60);
                ui.RefreshActiveView();
                var cantos = UIView(ui).GetZoomCorners();
                var f = (IEnumerable)capturar.Invoke(null, new object[] {ui.Document, vista, ids});
                var corpo = Prop(f.Cast<object>().Single(item => (int)Prop(item, "Key") == id), "Value");
                var pontos = ((IEnumerable)Prop(corpo, "Arestas")).Cast<XYZ>().ToArray();
                Func<XYZ,string> xy = p => String.Format(CultureInfo.InvariantCulture, "{0:F7}/{1:F7}", p.X, p.Y);
                var segmentos = new List<string>(pontos.Length / 2);
                for (int i=0; i<pontos.Length; i+=2)
                {
                    string a=xy(pontos[i]), b=xy(pontos[i+1]);
                    segmentos.Add(String.CompareOrdinal(a,b)<=0 ? a + "~" + b : b + "~" + a);
                }
                segmentos.Sort(StringComparer.Ordinal);
                using (var algoritmo = SHA256.Create())
                {
                    string hash = BitConverter.ToString(algoritmo.ComputeHash(System.Text.Encoding.ASCII.GetBytes(String.Join("|",segmentos)))).Replace("-","");
                    medicoes.Add(new { zoom = aproximar ? "perto" : "longe", id, diagonalVistaMm = cantos[0].DistanceTo(cantos[1])*304.8,
                        segmentos = segmentos.Count, sha256SegmentosXY = hash });
                }
            }
        }
        finally { UIView(ui).ZoomAndCenterRectangle(camera[0], camera[1]); ui.RefreshActiveView(); }
        return medicoes;
    }

    static object Evidencia(UIDocument ui, Dictionary<string, object> dados, Type tipo, bool ralo)
    {
        var sessao = tipo.GetProperty("Atual", Stat).GetValue(null, null);
        Exigir(sessao != null, "Inicie a prévia na vista.");
        var opcao = (ImplantacaoSanitaria)Prop(sessao, "Selecionada");
        bool planta = ui.ActiveGraphicalView is ViewPlan;
        int indice = (int)Prop(sessao, "Indice");
        string nome = String.Format(CultureInfo.InvariantCulture, "previa-{0}-{1:00}", planta ? "planta" : "3d", indice);
        var imagens = ExportarFamilias(ui, dados, opcao, nome);
        long revisao = (long)Prop(sessao, "RevisaoDesenhada");
        Exigir(revisao > 0 && revisao == (long)Prop(sessao, "RevisaoPreparada") &&
            (int)Prop(sessao, "VistaDesenhada") == ui.ActiveGraphicalView.Id.IntegerValue &&
            (int)Prop(sessao, "FamiliasDesenhadas") >= opcao.Pecas.Count &&
            (planta ? (int)Prop(sessao, "ArestasDeFamilias") > 0 : (int)Prop(sessao, "TriangulosDeFamilias") > 0),
            "O renderizador não confirmou o desenho das próprias famílias no último quadro da vista.");
        var conferir=(Func<UIDocument,object,Dictionary<string,object>,object>)dados["conferirMontagem"];
        var montagem = conferir(ui,sessao,dados);
        var conexoes = Inteiro(sessao,"ConexoesDesenhadas")>0 ? AmostrasConexoes(Prop(sessao,"MontagemDesenhada")) : new object[0];
        var camera = UIView(ui).GetZoomCorners().ToArray();
        var detalhes = new List<object>();
        try
        {
            foreach (var c in conexoes)
            {
                Enquadrar(ui,VerticesConexao(c),0.26);
                detalhes.Add(Exportar(ui,dados,nome+"-conexao-"+Prop(c,"Classe")+"-"+Prop(c,"InstanciaTemporariaId")));
            }
        }
        finally { UIView(ui).ZoomAndCenterRectangle(camera[0],camera[1]);ui.RefreshActiveView(); }
        var detalhesConexoes=indice==0 && planta ? TestarDetalhesConexoes(sessao,dados) : null;
        return new { estado = Estado(tipo, ralo), imagens, montagem, imagensConexoes=detalhes,detalhesConexoes, fontesPreservadas = AssinaturaFontes(ui.Document, ralo) == (string)dados["fontes"] };
    }

    static XYZ[] VerticesDaFamilia(UIDocument ui, Dictionary<string, object> dados, PosicaoPecaImplantacao pos)
    {
        var geometria = (Dictionary<int, object>)dados["familiasPorVista"];
        var item = ((IEnumerable)geometria[ui.ActiveGraphicalView.Id.IntegerValue]).Cast<object>().Single(k => (int)Prop(k, "Key") == pos.Id);
        var corpo = Prop(item, "Value");
        var vertices = ((IEnumerable)Prop(corpo, "Faces")).Cast<XYZ>().Concat(((IEnumerable)Prop(corpo, "Arestas")).Cast<XYZ>());
        var giro = Transform.CreateRotation(XYZ.BasisZ, pos.RotacaoGraus * Math.PI / 180);
        var original = Pe(pos.CentroOriginalMm);
        var proposto = Pe(pos.CentroPropostoMm);
        return vertices.Select(p => proposto + giro.OfVector(p - original)).ToArray();
    }

    static object[] ExportarFamilias(UIDocument ui, Dictionary<string, object> dados, ImplantacaoSanitaria opcao, string nome)
    {
        var arquivos = new List<object>();
        var camera = UIView(ui).GetZoomCorners().ToArray();
        try
        {
            var opcoes = (IReadOnlyList<ImplantacaoSanitaria>)dados["opcoes"];
            var geral = opcoes.SelectMany(o => o.Posicoes.SelectMany(p => p.ContornoPropostoMm)
                .Concat(o.Rede.Trechos.SelectMany(t => new[] { t.InicioMm, t.FimMm }))).Select(Pe).ToArray();
            Enquadrar(ui, geral, 0.8);
            arquivos.Add(Exportar(ui, dados, nome + "-conjunto"));
            foreach (var peca in opcao.Pecas)
            {
                var pos = opcao.Posicoes.Single(p => p.Id == peca.Id);
                Enquadrar(ui, VerticesDaFamilia(ui,dados,pos), 0.62);
                arquivos.Add(Exportar(ui, dados, nome + "-" + peca.Tipo));
            }
        }
        finally
        {
            if (camera[0].DistanceTo(camera[1]) > 1e-6) UIView(ui).ZoomAndCenterRectangle(camera[0], camera[1]);
            ui.RefreshActiveView();
        }
        return arquivos.ToArray();
    }

    static object Exportar(UIDocument ui, Dictionary<string, object> dados, string nome)
    {
        ui.RefreshActiveView();
        var caminho = Path.Combine((string)dados["pastaImagens"], nome + ".png");
        using (var op = new ImageExportOptions { ExportRange = ExportRange.VisibleRegionOfCurrentView, FilePath = caminho,
            HLRandWFViewsFileType = ImageFileType.PNG, ShadowViewsFileType = ImageFileType.PNG, PixelSize = 1500,
            ImageResolution = ImageResolution.DPI_150, ZoomType = ZoomFitType.FitToPage })
            ui.Document.ExportImage(op);
        var imagem = File.ReadAllBytes(caminho);
        Exigir(imagem.Length > 24 && imagem.Take(8).SequenceEqual(new byte[] {137,80,78,71,13,10,26,10}),
            "O Revit não exportou o PNG da vista: " + nome);
        using (var alg = SHA256.Create())
            return new { arquivo = caminho, bytes = imagem.Length, sha256 = BitConverter.ToString(alg.ComputeHash(imagem)).Replace("-", "") };
    }
}
