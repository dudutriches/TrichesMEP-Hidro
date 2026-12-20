using System;
using System.Runtime.InteropServices;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using TrichesMEP.Hidro.Core.Geometria;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Cancelada = Autodesk.Revit.Exceptions.OperationCanceledException;
using static TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria.JanelaNativa;

namespace TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria
{
    internal static class IndicacaoSaida
    {
        private sealed class Filtro : ISelectionFilter
        {
            public bool AllowElement(Element e) => DestinosDeDescarga.AceitaElemento(e) || ColetorPecasSanitarias.AceitaCategoria(e);
            public bool AllowReference(Reference r,XYZ ponto) => true;
        }

        internal static XYZ Escolher(UIDocument ui,XYZ centro,out Element elemento,string aviso)
        {
            elemento=null;
            const string instrucao="Clique fora das peças para indicar o rumo de saída ou clique em um tubo de queda. Tab alterna elementos sobrepostos. Esc cancela.";
            string mensagem=string.IsNullOrWhiteSpace(aviso) ? instrucao : aviso+" "+instrucao;
            var vista=ui.ActiveGraphicalView;
            if(!(vista is ViewPlan) && !(vista is View3D v3 && !v3.IsPerspective))
                throw new ArgumentException("Indique a saída em planta ou em vista 3D ortográfica.");
            var janela = JanelaDaVista.Obter(ui, vista.Id);
            var area = JanelaDaVista.Area(janela);
            using(var clique=new CliqueNaVista(ui.Application.MainWindowHandle,area))
            {
                Reference referencia;
                try
                {
                    referencia=ui.Selection.PickObject(ObjectType.PointOnElement,new Filtro(),mensagem);
                }
                catch(Cancelada) when(clique.Livre && ui.ActiveGraphicalView?.Id==vista.Id)
                {
                    var camera = JanelaDaVista.CapturarCamera(janela, vista);
                    if(!camera.TentarProjetar(clique.X,clique.Y,out var tela) ||
                        !ProjecaoCursorRamal.TentarNoNivel(tela,vista.ViewDirection.SemUnidade(),centro.EmMm(),out var noNivel))
                        throw new ArgumentException("Incline a vista para enxergar o piso ou indique o rumo em planta.");
                    return noNivel.EmPes();
                }
                elemento=ui.Document.GetElement(referencia);
                var ponto=referencia.GlobalPoint;
                if(!ponto.Finito()) throw new ArgumentException("O Revit não informou o ponto da referência selecionada.");
                if(vista is View3D) return ponto;
                // Em planta, o Z de Reference.GlobalPoint não identifica o pavimento.
                // O elemento foi escolhido pelo Revit (inclusive por TAB), nunca por menor distância na tela.
                if(elemento.Location is LocationCurve lc && lc.Curve is Line eixo)
                {
                    var a=eixo.GetEndPoint(0); var b=eixo.GetEndPoint(1);
                    return ProjecaoCursorRamal.PontoNoEixoEmPlanta(ponto.EmMm(),centro.Z*Medida.MmPorPe,a.EmMm(),b.EmMm()).EmPes();
                }
                if(elemento.Location is LocationPoint loc) return new XYZ(ponto.X,ponto.Y,loc.Point.Z);
                var caixa=elemento.get_BoundingBox(vista);
                return new XYZ(ponto.X,ponto.Y,caixa==null ? centro.Z : (caixa.Max.Z+caixa.Min.Z)/2);
            }
        }

        // PickObject reconhece a geometria que o Revit destaca e a navegação por TAB, mas
        // continua esperando quando se clica no vazio. Observar a soltura sem consumir o
        // mouse: se o seletor permaneceu aberto após processá-la, devolver o pixel ao comando.
        private sealed class CliqueNaVista : IDisposable
        {
            private const uint EsquerdoDown=0x201,EsquerdoUp=0x202;
            private readonly IntPtr _dono,_vista;
            private readonly AreaViewportRamal _area;
            private readonly Hook _callback;
            private IntPtr _hook,_alvo;
            private UIntPtr _timer;
            private bool _pressionado,_ativo=true;
            public bool Livre {get;private set;}
            public int X {get;private set;}
            public int Y {get;private set;}

            public CliqueNaVista(IntPtr dono,AreaViewportRamal area)
            {
                _dono=dono; _area=area; _vista=VistaDaSelecao(dono, area);
                if(_vista==IntPtr.Zero) throw new InvalidOperationException("A janela gráfica do Revit não está disponível para a indicação.");
                _callback=Observar;
                _hook=ObservarMensagens(_callback);
                if(_hook==IntPtr.Zero) throw new InvalidOperationException("Não foi possível iniciar a indicação na janela do Revit.");
            }
            private IntPtr Observar(int codigo,IntPtr retirada,IntPtr endereco)
            {
                if(_ativo && codigo>=0 && retirada==new IntPtr(1))
                {
                    var m=Marshal.PtrToStructure<Mensagem>(endereco);
                    bool naVista=m.Janela==_vista || IsChild(_vista,m.Janela);
                    if(!naVista && (m.Tipo==EsquerdoDown || m.Tipo==EsquerdoUp) &&
                        GetAncestor(m.Janela,2)==GetAncestor(_vista,2))
                    {
                        var sobCursor=WindowFromPoint(m.Pos);
                        naVista=sobCursor==_vista || IsChild(_vista,sobCursor);
                    }
                    if(m.Tipo==0x113 && m.Janela==IntPtr.Zero && _timer!=UIntPtr.Zero &&
                        unchecked((ulong)m.WParam.ToInt64())==_timer.ToUInt64())
                    {
                        Desarmar();
                        var frente=GetForegroundWindow();
                        if((frente==_dono || frente==GetAncestor(_vista,2)) && GetKeyState(Esc)>=0)
                        {
                            // Apenas esta mensagem do temporizador encerra a seleção no vazio.
                            // Um Esc recebido do teclado (ou de automação) continua cancelando.
                            Livre=true;
                            m.ConverterEmEsc(endereco, _alvo);
                        }
                    }
                    else if(m.Tipo==KeyDown && m.WParam.ToInt64()==Esc) { Livre=false; Desarmar(); }
                    else if(m.Tipo==EsquerdoDown)
                    {
                        Desarmar(); Livre=false; _pressionado=naVista && _area.Contem(m.Pos.X,m.Pos.Y);
                    }
                    else if(m.Tipo==EsquerdoUp)
                    {
                        if(_pressionado && naVista && _area.Contem(m.Pos.X,m.Pos.Y))
                        {
                            X=m.Pos.X;Y=m.Pos.Y;_alvo=m.Janela;
                            _timer=SetTimer(IntPtr.Zero,UIntPtr.Zero,180,IntPtr.Zero);
                        }
                        _pressionado=false;
                    }
                    else if(m.Tipo==0x207 || m.Tipo==0x20a || m.Tipo==0x204) { _pressionado=false; Desarmar(); }
                }
                return CallNextHookEx(_hook,codigo,retirada,endereco);
            }
            private void Desarmar()
            {
                if(_timer==UIntPtr.Zero) return;
                KillTimer(IntPtr.Zero,_timer);_timer=UIntPtr.Zero;
            }
            public void Dispose()
            {
                _ativo=false; Desarmar();
                RemoverOuReter(ref _hook, _callback);
            }
            [DllImport("user32.dll")] private static extern UIntPtr SetTimer(IntPtr janela,UIntPtr id,uint duracao,IntPtr callback);
            [DllImport("user32.dll")] private static extern bool KillTimer(IntPtr janela,UIntPtr id);
        }
    }
}
