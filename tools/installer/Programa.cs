using System;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

internal static class Programa
{
    private const string Titulo = "Instalador TRICHESMEP Hidro";

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length != 0) return ExecutarTeste(args);
        Application.EnableVisualStyles();
        if (MessageBox.Show(
            "Instalar o TRICHESMEP Hidro " + PacoteInfo.Versao + " no Autodesk Revit 2023?\n\n" +
            "O suplemento será instalado somente para a sua conta do Windows. Feche o Revit antes de continuar.",
            Titulo, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return 2;
        try
        {
            string resultado = ExecutarComProgresso();
            MessageBox.Show(resultado, Titulo, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return 0;
        }
        catch (Exception erro)
        {
            MessageBox.Show(erro.Message, Titulo, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }

    private static string ExecutarComProgresso()
    {
        string resultado = null;
        Exception falha = null;
        using (var janela = new Form
        {
            Text = Titulo, ClientSize = new Size(430, 93), AutoScaleMode = AutoScaleMode.Font,
            Padding = new Padding(18), ControlBox = false, FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterScreen, UseWaitCursor = true
        })
        {
            var estado = new Label { Text = "Conferindo os requisitos do Revit 2023…", Dock = DockStyle.Top, Height = 34 };
            var barra = new ProgressBar { Dock = DockStyle.Bottom, Height = 14, Style = ProgressBarStyle.Marquee };
            janela.Controls.Add(estado);
            janela.Controls.Add(barra);
            janela.Shown += async (sender, args) =>
            {
                try
                {
                    IProgress<string> progresso = new Progress<string>(texto => estado.Text = texto);
                    resultado = await Task.Run(() => Instalacao.Executar(null, progresso.Report));
                }
                catch (Exception erro) { falha = erro; }
                finally { janela.Close(); }
            };
            Application.Run(janela);
        }
        if (falha != null) throw falha;
        return resultado;
    }

    private static int ExecutarTeste(string[] args)
    {
        string recibo = null;
        try
        {
            if (args.Length != 2 || !String.Equals(args[0], "/teste", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Use /teste seguido do caminho para uma pasta de ensaio existente.");
            string pasta = Instalacao.PastaDeTeste(args[1]);
            recibo = Path.Combine(pasta, "recibo.txt");
            string resultado = Instalacao.Executar(pasta, null);
            File.WriteAllText(recibo, "OK\n" + resultado);
            return 0;
        }
        catch (Exception erro)
        {
            if (recibo != null) File.WriteAllText(recibo, "ERRO\n" + erro.Message);
            else Console.Error.WriteLine(erro.Message);
            return 1;
        }
    }
}
