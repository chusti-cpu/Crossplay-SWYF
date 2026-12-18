// Crossplay: capture one chosen HWND, never the desktop. No files or network.
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <shellapi.h>
#include <d3d11.h>
#include <d2d1_1.h>
#include <winrt/Windows.Foundation.h>
#include <winrt/Windows.Graphics.Capture.h>
#include <winrt/Windows.Graphics.DirectX.Direct3D11.h>
#include <windows.graphics.capture.interop.h>
#include <windows.graphics.directx.direct3d11.interop.h>
#include <algorithm>
#include <atomic>
#include <chrono>
#include <cmath>
#include <memory>

namespace cap = winrt::Windows::Graphics::Capture;
namespace dx = winrt::Windows::Graphics::DirectX;
using ::Windows::Graphics::DirectX::Direct3D11::IDirect3DDxgiInterfaceAccess;
using winrt::com_ptr;
using winrt::check_hresult;

#include "Sound.h"
constexpr int MaxWidth = 1280, MaxHeight = 720;
constexpr auto Format = dx::DirectXPixelFormat::B8G8R8A8UIntNormalized;

// Single writer. A reader accepts the pixels only if the two reads of sequence
// around its copy are equal and even. Status 3 is an optional shutdown request.
struct SharedFrame {
    volatile LONG sequence, width, height, status;
    BYTE reserved[48];
    DWORD pixels[MaxWidth * MaxHeight];

    void setStatus(LONG value) {
        LONG old = status;
        if (old != 3 && old != value) InterlockedCompareExchange(&status, value, old);
    }

    void publish(const D3D11_MAPPED_SUBRESOURCE& source, int w, int h) {
        InterlockedIncrement(&sequence);
        width = w;
        height = h;
        auto* data = static_cast<const BYTE*>(source.pData);
        // Unity Texture2D starts at the lower left. Keep any transparent
        // DWM margins opaque so the desktop below the app cannot bleed in.
        for (int y = 0; y < h; ++y) {
            const auto* src = reinterpret_cast<const DWORD*>(data + y * source.RowPitch);
            auto* dst = pixels + (h - 1 - y) * w;
            for (int x = 0; x < w; ++x) dst[x] = src[x] | 0xff000000u;
        }
        InterlockedIncrement(&sequence);
        setStatus(1);
    }
};
static_assert(offsetof(SharedFrame, pixels) == 64);

// Downscale on the GPU before reading back, so even a 4K browser has at most
// one 720p transfer per frame. Keep the staging and render textures across frames.
class Renderer {
    com_ptr<ID3D11Device> gpu;
    com_ptr<ID3D11DeviceContext> context;
    com_ptr<ID2D1DeviceContext> draw;
    com_ptr<ID3D11Texture2D> output, staging;
    int width = 0, height = 0;

    com_ptr<ID2D1Bitmap1> bitmap(IDXGISurface* surface, bool target) {
        auto options = target ? D2D1_BITMAP_OPTIONS_TARGET | D2D1_BITMAP_OPTIONS_CANNOT_DRAW
                              : D2D1_BITMAP_OPTIONS_NONE;
        const auto props = D2D1::BitmapProperties1(options,
            D2D1::PixelFormat(DXGI_FORMAT_B8G8R8A8_UNORM, D2D1_ALPHA_MODE_IGNORE));
        com_ptr<ID2D1Bitmap1> result;
        check_hresult(draw->CreateBitmapFromDxgiSurface(surface, &props, result.put()));
        return result;
    }

    void resize(int w, int h) {
        const double scale = std::min({1.0, double(MaxWidth) / w, double(MaxHeight) / h});
        const int nw = std::max(1, int(std::round(w * scale)));
        const int nh = std::max(1, int(std::round(h * scale)));
        if (nw == width && nh == height) return;
        width = nw;
        height = nh;
        draw->SetTarget(nullptr);
        output = nullptr;
        staging = nullptr;
        D3D11_TEXTURE2D_DESC desc{};
        desc.Width = width;
        desc.Height = height;
        desc.MipLevels = desc.ArraySize = desc.SampleDesc.Count = 1;
        desc.Format = DXGI_FORMAT_B8G8R8A8_UNORM;
        desc.BindFlags = D3D11_BIND_RENDER_TARGET | D3D11_BIND_SHADER_RESOURCE;
        check_hresult(gpu->CreateTexture2D(&desc, nullptr, output.put()));
        draw->SetTarget(bitmap(output.as<IDXGISurface>().get(), true).get());
        desc.BindFlags = 0;
        desc.Usage = D3D11_USAGE_STAGING;
        desc.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
        check_hresult(gpu->CreateTexture2D(&desc, nullptr, staging.put()));
    }

public:
    dx::Direct3D11::IDirect3DDevice device{nullptr};

    Renderer() {
        check_hresult(D3D11CreateDevice(nullptr, D3D_DRIVER_TYPE_HARDWARE, nullptr,
            D3D11_CREATE_DEVICE_BGRA_SUPPORT, nullptr, 0, D3D11_SDK_VERSION,
            gpu.put(), nullptr, context.put()));
        auto dxgi = gpu.as<IDXGIDevice>();
        com_ptr<IInspectable> inspectable;
        check_hresult(CreateDirect3D11DeviceFromDXGIDevice(dxgi.get(), inspectable.put()));
        device = inspectable.as<dx::Direct3D11::IDirect3DDevice>();
        com_ptr<ID2D1Factory1> factory;
        com_ptr<ID2D1Device> d2d;
        check_hresult(D2D1CreateFactory(D2D1_FACTORY_TYPE_SINGLE_THREADED, factory.put()));
        check_hresult(factory->CreateDevice(dxgi.get(), d2d.put()));
        check_hresult(d2d->CreateDeviceContext(D2D1_DEVICE_CONTEXT_OPTIONS_NONE, draw.put()));
    }

    void render(const cap::Direct3D11CaptureFrame& frame, SharedFrame& shared) {
        const auto size = frame.ContentSize();
        resize(size.Width, size.Height);
        com_ptr<IDXGISurface> surface;
        check_hresult(frame.Surface().as<IDirect3DDxgiInterfaceAccess>()->GetInterface(
            __uuidof(IDXGISurface), surface.put_void()));
        auto source = bitmap(surface.get(), false);
        const auto dest = D2D1::RectF(0, 0, float(width), float(height));
        draw->BeginDraw();
        draw->DrawBitmap(source.get(), &dest, 1.0f, D2D1_INTERPOLATION_MODE_LINEAR, nullptr);
        check_hresult(draw->EndDraw());
        context->CopyResource(staging.get(), output.get());
        D3D11_MAPPED_SUBRESOURCE mapped{};
        check_hresult(context->Map(staging.get(), 0, D3D11_MAP_READ, 0, &mapped));
        shared.publish(mapped, width, height);
        context->Unmap(staging.get(), 0);
    }
};

static void capture(HWND target, HANDLE parent, SharedFrame& shared) {
    using namespace std::chrono;
    if (!cap::GraphicsCaptureSession::IsSupported()) throw winrt::hresult_not_implemented();
    auto factory = winrt::get_activation_factory<cap::GraphicsCaptureItem, IGraphicsCaptureItemInterop>();
    cap::GraphicsCaptureItem item{nullptr};
    check_hresult(factory->CreateForWindow(target, winrt::guid_of<cap::GraphicsCaptureItem>(),
                                         winrt::put_abi(item)));
    auto closed = std::make_shared<std::atomic_bool>(false);
    auto onClose = item.Closed(winrt::auto_revoke, [closed](auto&&, auto&&) { *closed = true; });
    Renderer renderer;
    auto size = item.Size();
    auto pool = cap::Direct3D11CaptureFramePool::CreateFreeThreaded(renderer.device, Format, 2, size);
    auto session = pool.CreateCaptureSession(item);
    if (session.try_as<cap::IGraphicsCaptureSession2>()) session.IsCursorCaptureEnabled(false);
    session.StartCapture();

    auto next = steady_clock::now();
    while (shared.status != 3 && !*closed && IsWindow(target)) {
        if (WaitForSingleObject(parent, 0) != WAIT_TIMEOUT) break;
        if (IsIconic(target)) {
            shared.setStatus(2);
            if (WaitForSingleObject(parent, 150) != WAIT_TIMEOUT) break;
            next = steady_clock::now();
            continue;
        }
        if (auto frame = pool.TryGetNextFrame()) {
            // Drop old frames when the source refresh rate exceeds ours.
            if (auto newer = pool.TryGetNextFrame()) frame = std::move(newer);
            auto actual = frame.ContentSize();
            if (actual.Width > 0 && actual.Height > 0) {
                if (actual.Width != size.Width || actual.Height != size.Height) {
                    frame.Close();
                    size = actual;
                    pool.Recreate(renderer.device, Format, 2, size);
                } else {
                    renderer.render(frame, shared);
                }
            }
        }
        next += microseconds(33333);
        auto now = steady_clock::now();
        if (next < now) next = now;
        if (WaitForSingleObject(parent, DWORD(ceil<milliseconds>(next - now).count())) != WAIT_TIMEOUT)
            break;
    }
    shared.setStatus(-1);
    session.Close();
    pool.Close();
}

int WINAPI wWinMain(HINSTANCE, HINSTANCE, PWSTR, int) {
    int count = 0;
    auto args = CommandLineToArgvW(GetCommandLineW(), &count);
    if (!args || count != 4) return 1;
    HWND target = reinterpret_cast<HWND>(_wcstoui64(args[1], nullptr, 10));
    winrt::handle parent{OpenProcess(SYNCHRONIZE, FALSE, wcstoul(args[2], nullptr, 10))};
    winrt::handle mapping{OpenFileMappingW(FILE_MAP_WRITE, FALSE, args[3])};
    LocalFree(args);
    if (!mapping) return 2;
    auto* shared = static_cast<SharedFrame*>(
        MapViewOfFile(mapping.get(), FILE_MAP_WRITE, 0, 0, sizeof(SharedFrame)));
    if (!shared) return 3;
    int result = 0;
    try {
        if (!parent || !IsWindow(target)) {
            shared->setStatus(-1);
        } else {
            winrt::init_apartment();
            DWORD pid=0;
            GetWindowThreadProcessId(target,&pid);
            // Old mappings have no sound extension.
            std::jthread worker;
            auto extended=MapViewOfFile(mapping.get(),FILE_MAP_WRITE,0,0,sizeof(SharedFrame)+sizeof(Sound));
            if(extended && shared->reserved[0]==42)
                worker=std::jthread(audioWorker,reinterpret_cast<Sound*>(static_cast<BYTE*>(extended)+sizeof(SharedFrame)),pid);
            capture(target, parent.get(), *shared);
            if(worker.joinable()){worker.request_stop();worker.join();}
            if(extended)UnmapViewOfFile(extended);
            winrt::uninit_apartment();
        }
    } catch (...) {
        shared->setStatus(IsWindow(target) ? -2 : -1);
        result = winrt::to_hresult();
    }
    UnmapViewOfFile(shared);
    return result;
}

