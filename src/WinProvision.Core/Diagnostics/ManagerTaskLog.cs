// Bloco por tarefa portado de UniGetUI ManagerLogger/ProcessTaskLogger — Copyright (c) 2025 Martí Climent — MIT License.
// Origem: https://github.com/Devolutions/UniGetUI. Ver THIRD-PARTY-NOTICES.md (BLOCO-52).
namespace WinProvision.Core.Diagnostics;

/// <summary>
/// Acumula a saída de uma tarefa de um gerenciador (ou download) e grava o bloco inteiro ao fechar, para que tarefas
/// paralelas não se misturem. Como no UniGetUI, cada fluxo guarda no máximo as últimas 1000 linhas.
/// STDOUT sai como <c>Debug</c> (some com o filtro de nível) e STDERR como <c>Warning</c>.
/// </summary>
public sealed class ManagerTaskLog
{
    public const int MaxRetainedLines = 1000;

    private readonly AppendLogWriter _writer;
    private readonly string _module;
    private readonly Lock _gate = new();
    private readonly Queue<string> _output = new();
    private readonly Queue<string> _errors = new();
    private readonly string _start;

    public ManagerTaskLog(AppendLogWriter writer, string module, string title)
    {
        _writer = writer ?? throw new ArgumentNullException(nameof(writer));
        _module = module;
        _start = AppendLogWriter.Format(LogLevel.Info, module, title);
    }

    public void Output(string line) => Add(_output, LogLevel.Debug, line);

    public void Error(string line) => Add(_errors, LogLevel.Warning, line);

    public void Close(bool success, string result)
    {
        lock (_gate)
        {
            _writer.Write([
                _start,
                .. _output,
                .. _errors,
                AppendLogWriter.Format(success ? LogLevel.Info : LogLevel.Error, _module, result),
            ]);
        }
    }

    private void Add(Queue<string> target, LogLevel level, string line)
    {
        // Linhas em branco, spinners e barras de progresso só incham o arquivo.
        if (line.AsSpan().Trim().Length < 2 || line.AsSpan().IndexOfAny('█', '▒') >= 0)
            return;

        lock (_gate)
        {
            target.Enqueue(AppendLogWriter.Format(level, _module, "  " + line));
            if (target.Count > MaxRetainedLines)
                target.Dequeue();
        }
    }
}
