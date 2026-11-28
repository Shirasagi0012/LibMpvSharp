using System.Numerics;
using Avalonia;
using Vortice.D3DCompiler;
using Vortice.Direct3D;
using Vortice.Direct3D11;

namespace LibMpvSharp.Avalonia;

internal static class D3dWhiteScale
{
    private const string Source = """
        float4 vertex(uint id : SV_VertexID) : SV_Position {
            return float4(id == 1 ? 3 : -1, id == 2 ? -3 : 1, 0, 1);
        }
        cbuffer White { float scale; };
        float4 pixel() : SV_Target { return float4(scale, scale, scale, 1); }
        """;
    private static readonly Lazy<ReadOnlyMemory<byte>> Vertex = new(() => Compiler.Compile(Source, "vertex", "white.hlsl", "vs_4_0"));
    private static readonly Lazy<ReadOnlyMemory<byte>> Pixel = new(() => Compiler.Compile(Source, "pixel", "white.hlsl", "ps_4_0"));

    // Record once per texture/white level. ExecuteCommandList restores mpv's immediate context.
    internal static ID3D11CommandList Record(ID3D11Device device, ID3D11Texture2D texture, PixelSize size, float scale)
    {
        using var ctx = device.CreateDeferredContext();
        using var target = device.CreateRenderTargetView(texture);
        using var vs = device.CreateVertexShader(Vertex.Value.Span);
        using var ps = device.CreatePixelShader(Pixel.Value.Span);
        using var blend = device.CreateBlendState(new BlendDescription(Blend.Zero, Blend.SourceColor, Blend.Zero, Blend.One));
        using var buffer = device.CreateBuffer<Vector4>([new Vector4(scale)], BindFlags.ConstantBuffer);
        ctx.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        ctx.VSSetShader(vs);
        ctx.PSSetShader(ps);
        ctx.PSSetConstantBuffer(0, buffer);
        ctx.OMSetRenderTargets(target);
        ctx.OMSetBlendState(blend);
        ctx.RSSetViewport(0, 0, size.Width, size.Height);
        ctx.Draw(3, 0);
        return ctx.FinishCommandList(false);
    }
}
