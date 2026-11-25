using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using TrichesMEP.Hidro.Core.Infra;
using TrichesMEP.Hidro.Core.ModelagemHidrossanitaria;
using Cancelada = Autodesk.Revit.Exceptions.OperationCanceledException;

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
            var janela=ui.GetOpenUIViews().First(v=>v.ViewId==vista.Id);
            var area=SessaoTracadoRamal.AreaDaVista(ui,vista.Id);
            using(var clique=new CliqueNaVista(ui.Application.MainWindowHandle,area))
            {
                Reference referencia;
                try
                {
                    referencia=ui.Selection.PickObject(ObjectType.PointOnElement,new Filtro(),mensagem);
                }
                catch(Cancelada) when(clique.Livre && ui.ActiveGraphicalView?.Id==vista.Id)
                {
                    var ret=janela.GetWindowRectangle();
                    var cantos=janela.GetZoomCorners();
                    var camera=new QuadroCursorRamal(ret.Left,ret.Top,ret.Right,ret.Bottom,cantos[0].EmMm(),cantos[1].EmMm(),
                        vista.RightDirection.SemUnidade(),vista.UpDirection.SemUnidade());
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
                    return ProjecaoCursorRamal.PontoNoEixoEmPlanta(ponto.EmMm(),centro.Z*304.8,a.EmMm(),b.EmMm()).EmPes();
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
            private const uint EsquerdoDown=0x201,EsquerdoUp=0x202,KeyDown=0x100,KeyUp=0x101;
            private static readonly List<CliqueNaVista> Retidos=new List<CliqueNaVista>();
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
                _dono=dono; _area=area; _vista=EntradaViewportRamal.LocalizarVista(dono,area);
                if(_vista==IntPtr.Zero)
                {
                    var ponto=new Pixel { X=(area.Esquerda+area.Direita)/2,Y=(area.Topo+area.Base)/2 };
                    for(var j=WindowFromPoint(ponto);j!=IntPtr.Zero && GetWindowThreadProcessId(j,out _)==GetCurrentThreadId();j=GetParent(j))
                        if(JanelaNativa.Area(j,out var encontrada) && area.MesmaArea(encontrada)) { _vista=j; break; }
                }
                if(_vista==IntPtr.Zero) throw new InvalidOperationException("A janela gráfica do Revit não está disponível para a indicação.");
                _callback=Observar;
                _hook=SetWindowsHookEx(3,_callback,IntPtr.Zero,GetCurrentThreadId());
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
                        unchecked((ulong)m.Tecla.ToInt64())==_timer.ToUInt64())
                    {
                        Desarmar();
                        var frente=GetForegroundWindow();
                        if((frente==_dono || frente==GetAncestor(_vista,2)) && GetKeyState(27)>=0)
                        {
                            // Apenas esta mensagem do temporizador encerra a seleção no vazio.
                            // Um Esc recebido do teclado (ou de automação) continua cancelando.
                            Livre=true; m.Janela=_alvo; m.Tipo=KeyDown; m.Tecla=new IntPtr(27);
                            m.Parametro=new IntPtr(0x10001);
                            Marshal.StructureToPtr(m,endereco,false);
                            PostMessage(_alvo,KeyUp,new IntPtr(27),new IntPtr(unchecked((int)0xc0010001)));
                        }
                    }
                    else if(m.Tipo==KeyDown && m.Tecla.ToInt64()==27) { Livre=false; Desarmar(); }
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
                if(_hook==IntPtr.Zero) return;
                if(UnhookWindowsHookEx(_hook)) _hook=IntPtr.Zero;
                else Retidos.Add(this);
            }
            [StructLayout(LayoutKind.Sequential)] private struct Pixel { public int X,Y; }
            [StructLayout(LayoutKind.Sequential)] private struct Mensagem {
                public IntPtr Janela; public uint Tipo; public IntPtr Tecla,Parametro; public uint Tempo; public Pixel Pos; public uint Privado;
            }
            private delegate IntPtr Hook(int codigo,IntPtr removida,IntPtr endereco);
            [DllImport("user32.dll")] private static extern IntPtr SetWindowsHookEx(int tipo,Hook callback,IntPtr modulo,uint thread);
            [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hook);
            [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hook,int codigo,IntPtr removida,IntPtr endereco);
            [DllImport("user32.dll")] private static extern UIntPtr SetTimer(IntPtr janela,UIntPtr id,uint duracao,IntPtr callback);
            [DllImport("user32.dll")] private static extern bool KillTimer(IntPtr janela,UIntPtr id);
            [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr janela,uint msg,IntPtr wParam,IntPtr lParam);
            [DllImport("user32.dll")] private static extern short GetKeyState(int tecla);
            [DllImport("user32.dll")] private static extern bool IsChild(IntPtr pai,IntPtr janela);
            [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Pixel pos);
            [DllImport("user32.dll")] private static extern IntPtr GetParent(IntPtr janela);
            [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr janela,uint tipo);
            [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
            [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr janela,out uint processo);
            [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
        }
    }
}
