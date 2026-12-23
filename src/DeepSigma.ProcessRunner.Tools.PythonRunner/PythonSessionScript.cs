namespace DeepSigma.ProcessRunner.Tools.PythonRunner;

/// <summary>
/// The Python side of <see cref="PythonSession"/>, passed to the interpreter with '-c'.
/// </summary>
/// <remarks>
/// Protocol, one JSON object per line:
/// <list type="bullet">
/// <item>.NET to Python, on stdin: <c>{"id": n, "code": "..."}</c>.</item>
/// <item>Python to .NET, on stdout, each line prefixed with a random marker (argv[1]):
/// <c>{"type": "ready", "version": "3.x.y"}</c> once at startup;
/// <c>{"type": "stdout"|"stderr", "text": "..."}</c> for each line the code prints;
/// <c>{"type": "result", "id": n, "value": "repr or null", "error": null or {...}}</c> when a request finishes.</item>
/// </list>
/// Stdout lines without the marker come from elsewhere (e.g. a subprocess the code started, writing
/// straight to the inherited handle) and are treated as that request's output. JSON is written with
/// ensure_ascii, so every protocol line is plain ASCII whatever the console encoding.
/// </remarks>
internal static class PythonSessionScript
{
    public const string Code = """"
import ast, json, sys, traceback

MARK = sys.argv[1]
_proto = sys.stdout
_real_stderr = sys.stderr

def _send(message):
    _proto.write(MARK + json.dumps(message, ensure_ascii=True) + "\n")
    _proto.flush()

class _Lines:
    """Captures what the code prints and sends it line by line as it is written."""
    def __init__(self, kind):
        self.kind = kind
        self.buffer = ""
    def write(self, text):
        if not isinstance(text, str):
            text = str(text)
        self.buffer += text
        while "\n" in self.buffer:
            line, self.buffer = self.buffer.split("\n", 1)
            _send({"type": self.kind, "text": line})
        return len(text)
    def flush(self):
        pass
    def finish(self):
        if self.buffer:
            _send({"type": self.kind, "text": self.buffer})
            self.buffer = ""
    def isatty(self):
        return False
    @property
    def encoding(self):
        return "utf-8"

_namespace = {"__name__": "__main__", "__builtins__": __builtins__}

def _run(code):
    tree = ast.parse(code, "<session>", "exec")
    last = None
    if tree.body and isinstance(tree.body[-1], ast.Expr):
        last = ast.Expression(tree.body.pop().value)
    exec(compile(tree, "<session>", "exec"), _namespace)
    if last is not None:
        value = eval(compile(last, "<session>", "eval"), _namespace)
        if value is not None:
            return repr(value)
    return None

def _describe(error):
    # Hide this script's own frames: start the traceback at the user's code.
    tb = error.__traceback__
    while tb is not None and tb.tb_frame.f_code.co_filename != "<session>":
        tb = tb.tb_next
    return {
        "type": type(error).__name__,
        "message": str(error),
        "traceback": "".join(traceback.format_exception(type(error), error, tb)),
    }

_send({"type": "ready", "version": sys.version.split()[0]})

while True:
    raw = sys.stdin.readline()
    if not raw:
        break
    request = json.loads(raw)
    out, err = _Lines("stdout"), _Lines("stderr")
    sys.stdout, sys.stderr = out, err
    value, error = None, None
    try:
        value = _run(request["code"])
    except BaseException as e:  # includes SystemExit, so exit() in user code does not end the session
        error = _describe(e)
    finally:
        out.finish()
        err.finish()
        sys.stdout, sys.stderr = _proto, _real_stderr
    _send({"type": "result", "id": request["id"], "value": value, "error": error})
"""";
}
