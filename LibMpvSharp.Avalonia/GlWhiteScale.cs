using Avalonia;
using Avalonia.OpenGL;
using static Avalonia.OpenGL.GlConsts;

namespace LibMpvSharp.Avalonia;

// Scale the completed FP16 framebuffer, including mpv's late subtitle/OSD draws.
// Multiplicative blending needs no intermediate texture. The presenter owns this GL context.
internal sealed unsafe class GlWhiteScale : IDisposable
{
    private const int GL_STENCIL_TEST = 0x0B90, GL_BLEND = 0x0BE2, GL_SRC_COLOR = 0x0300;
    private const int GL_ZERO = 0, GL_ONE = 1;
    private readonly GlInterface _gl;
    private readonly int _program, _vao, _buffer, _uniform;
    private readonly delegate* unmanaged<int, int, void> _blendFunc;
    private readonly delegate* unmanaged<int, void> _blendEquation, _disableAttribute;

    public GlWhiteScale(GlInterface gl)
    {
        _gl = gl;
        _blendFunc = (delegate* unmanaged<int, int, void>)gl.GetProcAddress("glBlendFunc");
        _blendEquation = (delegate* unmanaged<int, void>)gl.GetProcAddress("glBlendEquation");
        _disableAttribute = (delegate* unmanaged<int, void>)gl.GetProcAddress("glDisableVertexAttribArray");
        if (_blendFunc == null || _blendEquation == null || _disableAttribute == null)
            throw new NotSupportedException("GL blending is unavailable.");
        var version = gl.ContextInfo.Version;
        var es = version.Type == GlProfileType.OpenGLES;
        var modern = version.Major >= 3;
        var prefix = es ? (modern ? "#version 300 es\n" : "#version 100\n") + "precision highp float;\n"
            : modern ? "#version 130\n" : "#version 120\n";
        int vs = gl.CreateShader(GL_VERTEX_SHADER), ps = gl.CreateShader(GL_FRAGMENT_SHADER);
        try
        {
            var vertex = (modern ? "in" : "attribute") + " vec2 pos; void main() { gl_Position = vec4(pos, 0., 1.); }";
            var fragment = (modern ? "out vec4 color;\n" : "") + "uniform float scale; void main() { " +
                (modern ? "color" : "gl_FragColor") + " = vec4(vec3(scale), 1.); }";
            _program = gl.CreateProgram();
            if (gl.CompileShaderAndGetError(vs, prefix + vertex) is { } ve) throw new OpenGlException(ve);
            if (gl.CompileShaderAndGetError(ps, prefix + fragment) is { } pe) throw new OpenGlException(pe);
            gl.AttachShader(_program, vs);
            gl.AttachShader(_program, ps);
            gl.BindAttribLocationString(_program, 0, "pos");
            if (gl.LinkProgramAndGetError(_program) is { } le) throw new OpenGlException(le);
            _uniform = gl.GetUniformLocationString(_program, "scale");
            if (modern) _vao = gl.GenVertexArray();
            _buffer = gl.GenBuffer();
            gl.BindBuffer(GL_ARRAY_BUFFER, _buffer);
            float* vertices = stackalloc float[] { -1, -1, 3, -1, -1, 3 };
            gl.BufferData(GL_ARRAY_BUFFER, 6 * sizeof(float), (nint)vertices, GL_STATIC_DRAW);
            gl.BindBuffer(GL_ARRAY_BUFFER, 0);
        }
        catch { Dispose(); throw; }
        finally { gl.DeleteShader(vs); gl.DeleteShader(ps); }
    }

    public void Apply(int fbo, PixelSize size, float scale)
    {
        var gl = _gl;
        gl.BindFramebuffer(GL_FRAMEBUFFER, fbo);
        gl.Viewport(0, 0, size.Width, size.Height);
        gl.Disable(GL_SCISSOR_TEST);
        gl.Disable(GL_DEPTH_TEST);
        gl.Disable(GL_STENCIL_TEST);
        gl.Disable(GL_CULL_FACE);
        gl.Enable(GL_BLEND);
        _blendEquation(0x8006); // GL_FUNC_ADD
        _blendFunc(GL_ZERO, GL_SRC_COLOR);
        gl.UseProgram(_program);
        gl.Uniform1f(_uniform, scale);
        if (_vao != 0) gl.BindVertexArray(_vao);
        gl.BindBuffer(GL_ARRAY_BUFFER, _buffer);
        gl.EnableVertexAttribArray(0);
        gl.VertexAttribPointer(0, 2, GL_FLOAT, 0, 0, 0);
        gl.DrawArrays(GL_TRIANGLES, 0, 3);
        if (_vao != 0) gl.BindVertexArray(0);
        else _disableAttribute(0);
        gl.BindBuffer(GL_ARRAY_BUFFER, 0);
        gl.UseProgram(0);
        gl.Disable(GL_BLEND);
        _blendFunc(GL_ONE, GL_ZERO);
    }

    public void Dispose()
    {
        if (_vao != 0) _gl.DeleteVertexArray(_vao);
        if (_buffer != 0) _gl.DeleteBuffer(_buffer);
        if (_program != 0) _gl.DeleteProgram(_program);
    }
}
