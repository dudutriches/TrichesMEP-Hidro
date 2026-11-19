using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Events;
using Autodesk.Revit.UI;

// Observador passivo. Compilar separadamente com QaCommon.cs e Local.Execucao (C# 5).
// pedido.json: {"modo":"armar"}, {"modo":"estado"} ou {"modo":"desarmar"}.
// Armar DEPOIS de iniciar Tracar Ramal pelo ribbon: o hook mais novo observa a mensagem antes
// de o produto eventualmente troca-la por WM_NULL. Nao cria entrada nem chama acoes do produto.
// Nao abre, salva, fecha ou altera documentos. Nenhuma API Revit ou escrita de arquivo no hook.
// tempoMensagemMs (MSG.time): entrada na fila; tickSistemaMs (GetTickCount): instante observado.
// Mesma base de tempo desde o boot, uint com wrap em 2^32 ms. Comparar diferencas unchecked,
// como (int)(tempoMensagemMs - tickSistemaMs), somente em uma rodada menor que 2^31 ms.
// GetTickCount costuma ter resolucao de 10-16 ms: igualdade/proximidade de limites e inconclusiva.
// Um Esc ENFILEIRADO entre dois marcos com _montando/_ocupada verdadeiros, da mesma montagem,
// nao prova que foi PROCESSADO nesse intervalo. Os contadores escDurante... medem processamento.
// ProgressChanged/FailuresProcessing podem nao ocorrer; texto "Montando..." nao e marco interno.
public static class TaskCommand
{
    private const string Chave = "HidroQa.ObservadorEsc.v1";
    private const BindingFlags S = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private const BindingFlags I = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly string Pasta = Path.Combine(QaCommon.Root, "observador-esc");
    private static readonly string Arquivo = Path.Combine(QaCommon.Root, Local.BancadaPastaUi, Local.BancadaArquivoUi);

    public static string Run(UIApplication app, string root)
    {
        var r = new Dictionary<string, object> { { "ok", false }, { "utc", DateTime.UtcNow.ToString("o") },
            { "project_saved", false }, { "somenteObservacao", true } };
        try
        {
            QaCommon.Guard(app, QaCommon.Root);
            QaCommon.Require(String.Equals(Path.GetFullPath(root).TrimEnd('\\'), Pasta, StringComparison.OrdinalIgnoreCase), "Raiz inesperada.");
            SemRedirecionamento(Pasta);
            QaCommon.Require(Directory.Exists(Pasta), "Pasta do observador ausente.");
            string pedidoPath = Path.Combine(Pasta, "pedido.json");
            SemRedirecionamento(pedidoPath);
            var pedido = QaCommon.Object(QaCommon.Json.DeserializeObject(File.ReadAllText(pedidoPath)));
            string modo = QaCommon.Text(pedido["modo"]);
            QaCommon.Require(modo == "armar" || modo == "estado" || modo == "desarmar", "Modo permitido: armar, estado ou desarmar.");
            r["modo"] = modo;
            object residente = AppDomain.CurrentDomain.GetData(Chave);
            if (residente != null)
                QaCommon.Require((string)residente.GetType().GetProperty("Root").GetValue(residente, null) == Pasta, "Observador residente de outra raiz.");
            if (modo == "armar")
            {
                QaCommon.Require(residente == null || (bool)residente.GetType().GetProperty("LimpezaCompleta").GetValue(residente, null),
                    "Ja existe observador armado ou limpeza pendente. Desarme antes de armar novamente.");
                SemRedirecionamento(Arquivo);
                QaCommon.Require(File.Exists(Arquivo), "Copia UI esperada ausente.");
                UIDocument ui = app.ActiveUIDocument;
                Document doc = ui == null ? null : ui.Document;
                QaCommon.Require(doc != null && String.Equals(doc.PathName, Arquivo, StringComparison.OrdinalIgnoreCase)
                    && !doc.IsFamilyDocument && !doc.IsLinked && !doc.IsReadOnly && !doc.IsModifiable, "Ative a copia UI exata, editavel e sem transacao aberta.");
                string versao;
                Assembly plugin = QaCommon.InstalledPlugin(out versao);
                Type tipo = plugin.GetType("TrichesMEP.Hidro.Revit.ModelagemHidrossanitaria.SessaoTracadoRamal", true);
                FieldInfo campoAtual = tipo.GetField("_atual", S);
                object sessao = campoAtual.GetValue(null);
                QaCommon.Require(sessao != null && !(bool)F(sessao, "_descartada") && doc.Equals(F(sessao, "_doc")),
                    "Inicie Tracar Ramal na copia UI pelo ribbon antes de armar.");
                ElementId vista = (ElementId)F(sessao, "_vistaId");
                QaCommon.Require(ui.ActiveGraphicalView != null && ui.ActiveGraphicalView.Id == vista, "A vista ativa difere da sessao.");
                object entrada = F(sessao, "_entrada");
                QaCommon.Require(entrada != null && (IntPtr)F(entrada, "_hook") != IntPtr.Zero && !(bool)F(entrada, "_descartada")
                    && !(bool)F(entrada, "_falhou"), "O hook do produto precisa estar ativo antes do observador.");
                QaCommon.Require((uint)F(entrada, "_thread") == GetCurrentThreadId(), "Pedido fora da thread de entrada do Revit.");
                var novo = new Observador(app, doc, sessao, campoAtual, entrada, versao, plugin.ManifestModule.ModuleVersionId, vista.IntegerValue);
                // Mantem delegate/evento vivos mesmo se a instalacao parcial exigir nova tentativa de limpeza.
                AppDomain.CurrentDomain.SetData(Chave, novo);
                residente = novo;
                try { novo.Armar(); }
                catch { novo.Desarmar(); throw; }
            }
            if (residente == null)
            {
                r["observacao"] = new { armado = false, limpezaCompleta = true, eventos = new object[0] };
            }
            else
            {
                // Pode ser objeto de uma DLL anterior: AppDomain conserva a instancia e os delegates.
                if (modo == "desarmar") residente.GetType().GetMethod("Desarmar").Invoke(residente, null);
                r["observacao"] = residente.GetType().GetMethod("Ler").Invoke(residente, null);
                if (modo == "desarmar") QaCommon.Require((bool)residente.GetType().GetProperty("LimpezaCompleta").GetValue(residente, null),
                    "Limpeza incompleta. O delegate continua preservado; repita desarmar antes de outro ensaio.");
            }
            r["ok"] = true;
        }
        catch (Exception ex)
        {
            while (ex is TargetInvocationException && ex.InnerException != null) ex = ex.InnerException;
            r["erroHarness"] = ex.GetType().Name + ": " + ex.Message;
        }
        return QaCommon.Json.Serialize(r);
    }

    private static object F(object obj, string nome) { return obj.GetType().GetField(nome, I).GetValue(obj); }
    private static void SemRedirecionamento(string path)
    {
        for (string atual = Path.GetFullPath(path); !String.IsNullOrEmpty(atual); atual = Path.GetDirectoryName(atual))
            if (File.Exists(atual) || Directory.Exists(atual))
                QaCommon.Require((File.GetAttributes(atual) & FileAttributes.ReparsePoint) == 0, "Caminho redirecionado: " + atual);
    }

    public sealed class Observador
    {
        private const int Limite = 256;
        private readonly UIApplication _app;
        private readonly Document _doc;
        private readonly object _sessao, _entrada, _politica;
        private readonly FieldInfo _atual;
        private readonly Dictionary<string, FieldInfo> _campos;
        private readonly object _estado;
        private readonly PropertyInfo _pendente, _cancelar;
        private readonly Hook _callback;
        private readonly EventHandler<DocumentChangedEventArgs> _documentChanged;
        private readonly EventHandler<ProgressChangedEventArgs> _progressChanged;
        private readonly EventHandler<FailuresProcessingEventArgs> _failuresProcessing;
        private readonly uint _thread, _processo;
        private readonly int _montagensInicial, _vistaId;
        private readonly string _versao, _mvid, _armadoUtc;
        private readonly Queue<object> _eventos = new Queue<object>();
        private IntPtr _hook;
        private bool _armado, _inscrito, _inscritoProgresso, _inscritoFalhas;
        private int _sequencia, _descartados, _erros, _escRecebidos, _escDurante, _escCancelouDurante;
        private object _primeiroEscDurante;
        private string _ultimoErro;

        public string Root { get { return Pasta; } }
        public bool LimpezaCompleta { get { return !_armado && !_inscrito && !_inscritoProgresso && !_inscritoFalhas && _hook == IntPtr.Zero; } }

        internal Observador(UIApplication app, Document doc, object sessao, FieldInfo atual, object entrada, string versao, Guid mvid, int vistaId)
        {
            _app = app; _doc = doc; _sessao = sessao; _atual = atual; _entrada = entrada; _politica = F(entrada, "_entrada");
            _versao = versao; _mvid = mvid.ToString(); _vistaId = vistaId; _armadoUtc = DateTime.UtcNow.ToString("o");
            _thread = GetCurrentThreadId();
            uint processo; GetWindowThreadProcessId(app.MainWindowHandle, out processo); _processo = processo;
            QaCommon.Require(_processo != 0, "Processo Revit nao identificado.");
            string[] nomes = { "_montando", "_ocupada", "_montagens", "_descartada", "_invalidada" };
            _campos = nomes.ToDictionary(n => n, n => sessao.GetType().GetField(n, I));
            // Acao pendente e pedido de encerrar ficam no estado da sessao (EstadoTracadoRamal.Pedir); os registros
            // mantem as chaves _pendente e _cancelar.
            _estado = F(sessao, "_estado");
            _pendente = _estado == null ? null : _estado.GetType().GetProperty("Pendente");
            _cancelar = _estado == null ? null : _estado.GetType().GetProperty("CancelamentoPedido");
            QaCommon.Require(_campos.Values.All(f => f != null) && _pendente != null && _cancelar != null,
                "Campos observados nao correspondem ao plugin instalado.");
            _montagensInicial = Convert.ToInt32(_campos["_montagens"].GetValue(sessao));
            _callback = ObservarMensagem;
            _documentChanged = DocumentoAlterado;
            _progressChanged = delegate(object sender, ProgressChangedEventArgs e) { MarcoMontagem("ProgressChanged"); };
            _failuresProcessing = delegate(object sender, FailuresProcessingEventArgs e) { MarcoMontagem("FailuresProcessing"); };
        }

        public void Armar()
        {
            QaCommon.Require(GetCurrentThreadId() == _thread && LimpezaCompleta, "Observador ja ativo ou thread incorreta.");
            _hook = SetWindowsHookEx(3, _callback, IntPtr.Zero, _thread); // WH_GETMESSAGE local, instalado apos o produto.
            QaCommon.Require(_hook != IntPtr.Zero, "SetWindowsHookEx falhou: " + Marshal.GetLastWin32Error());
            _app.Application.DocumentChanged += _documentChanged;
            _inscrito = true;
            _app.Application.ProgressChanged += _progressChanged;
            _inscritoProgresso = true;
            _app.Application.FailuresProcessing += _failuresProcessing;
            _inscritoFalhas = true; _armado = true;
            Guardar(new { tipo = "armado", utc = _armadoUtc, tick = Stopwatch.GetTimestamp(), tickSistemaMs = GetTickCount(), flags = Flags() });
        }

        public void Desarmar()
        {
            QaCommon.Require(GetCurrentThreadId() == _thread, "Desarme fora da thread original.");
            _armado = false;
            if (_inscrito)
            {
                try { _app.Application.DocumentChanged -= _documentChanged; _inscrito = false; }
                catch (Exception ex) { ErroObservador("desinscrever DocumentChanged", ex); }
            }
            if (_inscritoProgresso)
            {
                try { _app.Application.ProgressChanged -= _progressChanged; _inscritoProgresso = false; }
                catch (Exception ex) { ErroObservador("desinscrever ProgressChanged", ex); }
            }
            if (_inscritoFalhas)
            {
                try { _app.Application.FailuresProcessing -= _failuresProcessing; _inscritoFalhas = false; }
                catch (Exception ex) { ErroObservador("desinscrever FailuresProcessing", ex); }
            }
            if (_hook != IntPtr.Zero)
            {
                if (UnhookWindowsHookEx(_hook)) _hook = IntPtr.Zero;
                else ErroObservador("UnhookWindowsHookEx", new InvalidOperationException(Marshal.GetLastWin32Error().ToString()));
            }
            // Se Unhook falhar, AppDomain continua guardando a instancia. O callback so encaminha mensagens.
            Guardar(new { tipo = "desarmado", utc = DateTime.UtcNow.ToString("o"), tick = Stopwatch.GetTimestamp(),
                tickSistemaMs = GetTickCount(), limpezaCompleta = LimpezaCompleta });
        }

        public object Ler()
        {
            QaCommon.Require(GetCurrentThreadId() == _thread, "Leitura fora da thread original.");
            UIDocument ui = _app.ActiveUIDocument;
            bool qaAtiva = ui != null && String.Equals(ui.Document.PathName, Arquivo, StringComparison.OrdinalIgnoreCase);
            return new { esquemaObservacao = 2, armado = _armado, limpezaCompleta = LimpezaCompleta, hookObservador = _hook.ToInt64(),
                inscricoes = new { documentChanged = _inscrito, progressChanged = _inscritoProgresso, failuresProcessing = _inscritoFalhas },
                documento = Arquivo, vistaId = _vistaId, qaAtiva = qaAtiva, sessaoEhAtual = Object.ReferenceEquals(_atual.GetValue(null), _sessao),
                versao = _versao, pluginMvid = _mvid, thread = _thread, processo = _processo, armadoUtc = _armadoUtc,
                frequenciaStopwatch = Stopwatch.Frequency, tickSistemaMs = GetTickCount(), montagensInicial = _montagensInicial,
                montagensDelta = Convert.ToInt32(_campos["_montagens"].GetValue(_sessao)) - _montagensInicial,
                flags = Flags(), eventos = _eventos.ToArray(), totalEventos = _sequencia, eventosDescartados = _descartados,
                limiteEventos = Limite, errosObservacao = _erros, ultimoErro = _ultimoErro, escRecebidos = _escRecebidos,
                escDuranteMontagem = _escDurante, escCancelouDuranteMontagem = _escCancelouDurante, primeiroEscDuranteMontagem = _primeiroEscDurante,
                relogioSistema = "MSG.time e GetTickCount: ms desde boot, uint com wrap em 2^32 ms. Diferencas signed unchecked exigem rodada menor que 2^31 ms. Resolucao tipica 10-16 ms; limites iguais/proximos sao inconclusivos.",
                limiteEnfileiramento = "Correlacionar MSG.time offline somente entre marcos internos da mesma montagem (_montando/_ocupada true), com margem para resolucao e sem lacunas/erros. Ausencia de marcos nao prova ausencia da tecla durante a montagem.",
                limiteProva = "escDuranteMontagem/escCancelouDuranteMontagem medem processamento no hook, nao enfileiramento. Nao determina origem fisica/CUA, instante dentro de Commit, nem conectividade da montagem." };
        }

        // Somente campos gerenciados do produto/Core; nenhum Document, Element ou getter da API Revit.
        private Dictionary<string, object> Flags()
        {
            var d = new Dictionary<string, object>();
            foreach (var campo in _campos)
            {
                object valor = campo.Value.GetValue(_sessao);
                d[campo.Key] = valor != null && valor.GetType().IsEnum ? valor.ToString() : valor;
            }
            d["_pendente"] = _pendente.GetValue(_estado, null).ToString();
            d["_cancelar"] = _cancelar.GetValue(_estado, null);
            d["hookProduto"] = ((IntPtr)F(_entrada, "_hook")).ToInt64();
            d["entradaDescartada"] = F(_entrada, "_descartada");
            d["entradaFalhou"] = F(_entrada, "_falhou");
            d["habilitada"] = _politica.GetType().GetProperty("Habilitada").GetValue(_politica, null);
            return d;
        }

        private IntPtr ObservarMensagem(int codigo, IntPtr removida, IntPtr ponteiro)
        {
            Mensagem mensagem = new Mensagem();
            Dictionary<string, object> antes = null;
            long tick = 0; uint tickSistema = 0; string utc = null;
            bool registrar = false;
            if (_armado && codigo >= 0 && removida == new IntPtr(1))
            {
                try
                {
                    mensagem = (Mensagem)Marshal.PtrToStructure(ponteiro, typeof(Mensagem));
                    bool teclado = mensagem.Tipo == 0x100 || mensagem.Tipo == 0x101 || mensagem.Tipo == 0x104 || mensagem.Tipo == 0x105;
                    long tecla = mensagem.WParam.ToInt64();
                    bool permitido = teclado && (tecla == 27 || tecla == 13 || tecla == 32)
                        || mensagem.Tipo >= 0x201 && mensagem.Tipo <= 0x206;
                    uint processo;
                    registrar = permitido && mensagem.Janela != IntPtr.Zero
                        && GetWindowThreadProcessId(mensagem.Janela, out processo) == _thread && processo == _processo;
                    if (registrar) { tick = Stopwatch.GetTimestamp(); tickSistema = GetTickCount(); utc = DateTime.UtcNow.ToString("o"); antes = Flags(); }
                }
                catch (Exception ex) { registrar = false; ErroObservador("hook antes", ex); }
            }
            // Sempre exatamente uma chamada. Nao escrever na MSG e nao substituir o retorno da cadeia.
            IntPtr retorno = CallNextHookEx(_hook, codigo, removida, ponteiro);
            if (registrar)
            {
                try
                {
                    uint tickSistemaDepois = GetTickCount();
                    var depois = Flags();
                    var mensagemDepois = (Mensagem)Marshal.PtrToStructure(ponteiro, typeof(Mensagem));
                    bool esc = mensagem.Tipo == 0x100 && mensagem.WParam == new IntPtr(27);
                    bool repetida = (mensagem.LParam.ToInt64() & (1L << 30)) != 0;
                    bool durante = esc && (bool)antes["_montando"] && (bool)antes["_ocupada"];
                    bool cancelou = durante && !repetida && !(bool)antes["_cancelar"] && (bool)depois["_cancelar"];
                    object registro = new { tipo = "mensagem", utc = utc, tick = tick, tickDepois = Stopwatch.GetTimestamp(),
                        tickSistemaMs = tickSistema, tickSistemaDepoisMs = tickSistemaDepois,
                        thread = _thread, hwnd = mensagem.Janela.ToInt64(), mensagem = mensagem.Tipo, wParam = mensagem.WParam.ToInt64(),
                        lParam = mensagem.LParam.ToInt64(), tempoMensagemMs = mensagem.Tempo, xTela = mensagem.X, yTela = mensagem.Y,
                        repetida = repetida, mensagemDepois = mensagemDepois.Tipo, antes = antes, depois = depois,
                        escDuranteMontagem = durante, escCancelouDuranteMontagem = cancelou };
                    if (esc) _escRecebidos++;
                    if (durante) { _escDurante++; if (_primeiroEscDurante == null) _primeiroEscDurante = registro; }
                    if (cancelou) _escCancelouDurante++;
                    Guardar(registro);
                }
                catch (Exception ex) { ErroObservador("hook depois", ex); }
            }
            return retorno;
        }

        private void DocumentoAlterado(object sender, DocumentChangedEventArgs e)
        {
            if (!_armado) return;
            try
            {
                uint tickSistema = GetTickCount();
                if (!e.GetDocument().Equals(_doc)) return;
                long tick = Stopwatch.GetTimestamp(); string utc = DateTime.UtcNow.ToString("o");
                // Leitura permitida no evento Revit; nunca executada pelo hook Win32.
                var ids = e.GetAddedElementIds();
                Guardar(new { tipo = "DocumentChanged", utc = utc, tick = tick, tickSistemaMs = tickSistema, flags = Flags(),
                    adicionadosTotal = ids.Count, adicionados = ids.Select(id => id.IntegerValue).OrderBy(id => id).Take(128).ToArray(),
                    idsLimitados = ids.Count > 128 });
            }
            catch (Exception ex) { ErroObservador("DocumentChanged", ex); }
        }

        private void MarcoMontagem(string tipo)
        {
            // Eventos nativos somente observados: nao ler/alterar args, cancelar, bombear mensagens ou chamar produto.
            if (!_armado || GetCurrentThreadId() != _thread) return;
            try
            {
                uint tickSistema = GetTickCount();
                long tick = Stopwatch.GetTimestamp();
                if (!Object.ReferenceEquals(_atual.GetValue(null), _sessao) ||
                    !(bool)_campos["_montando"].GetValue(_sessao) || !(bool)_campos["_ocupada"].GetValue(_sessao)) return;
                var flags = Flags();
                if ((bool)flags["_descartada"] || (bool)flags["_invalidada"]) return;
                Guardar(new { tipo = tipo, utc = DateTime.UtcNow.ToString("o"), tick = tick,
                    tickSistemaMs = tickSistema, tickSistemaAposLeituraMs = GetTickCount(), thread = _thread, flags = flags });
            }
            catch (Exception ex) { ErroObservador(tipo, ex); }
        }

        private void Guardar(object registro)
        {
            _sequencia++;
            if (_eventos.Count == Limite) { _eventos.Dequeue(); _descartados++; }
            _eventos.Enqueue(registro);
        }
        private void ErroObservador(string etapa, Exception ex)
        {
            // Nunca propagar falhas de observacao para o hook ou para o evento Revit.
            try { _erros++; _ultimoErro = etapa + ": " + ex.GetType().Name + ": " + ex.Message; }
            catch { }
        }
    }

    private delegate IntPtr Hook(int codigo, IntPtr wParam, IntPtr lParam);
    [StructLayout(LayoutKind.Sequential)] private struct Mensagem
    { internal IntPtr Janela; internal uint Tipo; internal IntPtr WParam, LParam; internal uint Tempo; internal int X, Y; internal uint Privado; }
    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetWindowsHookEx(int tipo, Hook callback, IntPtr modulo, uint thread);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hook, int codigo, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr janela, out uint processo);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("kernel32.dll")] private static extern uint GetTickCount();
}
