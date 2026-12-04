// Minimal "game": a borderless fullscreen D3D11 window rendering on the high-performance (NVIDIA) GPU,
// presenting every vsync for N seconds, then exiting. Used to trigger NVIDIA Advanced Optimus Automatic.
using System.Diagnostics;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;

int seconds = args.Length > 0 && int.TryParse(args[0], out int s) ? s : 20;
ApplicationConfiguration.Initialize();
var form = new Form { FormBorderStyle = FormBorderStyle.None, WindowState = FormWindowState.Maximized, TopMost = true, Text = "FakeGame" };
form.Show();

using var factory = DXGI.CreateDXGIFactory2<IDXGIFactory6>(false);
factory.EnumAdapterByGpuPreference(0, GpuPreference.HighPerformance, out IDXGIAdapter1? adapter).CheckError();
Console.WriteLine($"Adapter: {adapter!.Description1.Description}");
D3D11.D3D11CreateDevice(adapter, DriverType.Unknown, DeviceCreationFlags.BgraSupport,
    [FeatureLevel.Level_11_0], out ID3D11Device? device, out ID3D11DeviceContext? context).CheckError();

var desc = new SwapChainDescription1
{
    Width = (uint)form.ClientSize.Width, Height = (uint)form.ClientSize.Height, Format = Format.B8G8R8A8_UNorm,
    BufferCount = 2, BufferUsage = Usage.RenderTargetOutput, SampleDescription = new SampleDescription(1, 0),
    SwapEffect = SwapEffect.FlipDiscard, Scaling = Scaling.Stretch
};
using var swapChain = factory.CreateSwapChainForHwnd(device!, form.Handle, desc);
using var backBuffer = swapChain.GetBuffer<ID3D11Texture2D>(0);
using var target = device!.CreateRenderTargetView(backBuffer);

var clock = Stopwatch.StartNew();
while (clock.Elapsed.TotalSeconds < seconds && !form.IsDisposed)
{
    Application.DoEvents();
    float t = (float)clock.Elapsed.TotalSeconds;
    context!.ClearRenderTargetView(target, new Color4(0.1f, 0.1f + 0.3f * MathF.Abs(MathF.Sin(t)), 0.2f, 1f));
    swapChain.Present(1, PresentFlags.None);
}
form.Close();
