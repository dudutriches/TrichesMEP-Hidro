using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace TrichesMEP.Hidro.Core.Config
{
    /// <summary>Erro de um campo, devolvido à página.</summary>
    public sealed class ErroCampo
    {
        public string Arquivo;
        public string Campo;
        public string Mensagem;
    }

    /// <summary>Resultado de qualquer operação do núcleo: ok, mensagem para o usuário, erros de campo e dados de retorno.</summary>
    public sealed class ResultadoOperacao
    {
        public bool Ok;
        public string Mensagem;
        public List<ErroCampo> Erros = new List<ErroCampo>();
        public JToken Dados;

        public static ResultadoOperacao Sucesso(string msg = null, JToken dados = null) =>
            new ResultadoOperacao { Ok = true, Mensagem = msg, Dados = dados };

        public static ResultadoOperacao Falha(string msg, IEnumerable<ErroCampo> erros = null)
        {
            var resultado = new ResultadoOperacao { Ok = false, Mensagem = msg };
            if (erros != null)
                resultado.Erros.AddRange(erros);
            return resultado;
        }
    }
}
