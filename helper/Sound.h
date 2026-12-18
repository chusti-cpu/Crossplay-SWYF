#pragma once
#include <audioclient.h>
#include <audioclientactivationparams.h>
#include <mmdeviceapi.h>
#include <wrl.h>
#include <thread>
#pragma comment(lib,"mmdevapi.lib")
#pragma comment(lib,"ole32.lib")
using namespace Microsoft::WRL;

struct Sound {
    volatile LONG request, ready, written;
    short samples[48000];
};
struct Completion final : RuntimeClass<RuntimeClassFlags<ClassicCom>, IActivateAudioInterfaceCompletionHandler, FtmBase> {
    winrt::handle done{CreateEvent(nullptr,TRUE,FALSE,nullptr)};
    HRESULT STDMETHODCALLTYPE ActivateCompleted(IActivateAudioInterfaceAsyncOperation*) override {
        SetEvent(done.get()); return S_OK;
    }
};
static void streamSound(Sound& ring,LONG token,DWORD pid,std::stop_token stop) {
    AUDIOCLIENT_ACTIVATION_PARAMS p{};
    p.ActivationType=AUDIOCLIENT_ACTIVATION_TYPE_PROCESS_LOOPBACK;
    p.ProcessLoopbackParams.TargetProcessId=pid;
    p.ProcessLoopbackParams.ProcessLoopbackMode=PROCESS_LOOPBACK_MODE_INCLUDE_TARGET_PROCESS_TREE;
    PROPVARIANT v{};
    v.vt=VT_BLOB; v.blob.cbSize=sizeof(p); v.blob.pBlobData=reinterpret_cast<BYTE*>(&p);
    auto cb=Make<Completion>();
    ComPtr<IActivateAudioInterfaceAsyncOperation> op;
    check_hresult(ActivateAudioInterfaceAsync(VIRTUAL_AUDIO_DEVICE_PROCESS_LOOPBACK,__uuidof(IAudioClient),&v,cb.Get(),&op));
    if(WaitForSingleObject(cb->done.get(),3000)!=WAIT_OBJECT_0) throw winrt::hresult_error(E_FAIL);
    HRESULT hr; ComPtr<IUnknown> obj;
    check_hresult(op->GetActivateResult(&hr,&obj)); check_hresult(hr);
    ComPtr<IAudioClient> client; check_hresult(obj.As(&client));
    WAVEFORMATEX fmt{WAVE_FORMAT_PCM,2,48000,192000,4,16,0};
    check_hresult(client->Initialize(AUDCLNT_SHAREMODE_SHARED,AUDCLNT_STREAMFLAGS_LOOPBACK|
        AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM|AUDCLNT_STREAMFLAGS_EVENTCALLBACK,200000,0,&fmt,nullptr));
    winrt::handle tick{CreateEvent(nullptr,FALSE,FALSE,nullptr)};
    check_hresult(client->SetEventHandle(tick.get()));
    ComPtr<IAudioCaptureClient> input;
    check_hresult(client->GetService(IID_PPV_ARGS(&input)));
    check_hresult(client->Start());
    unsigned n=0;
    InterlockedExchange(&ring.written,0);
    InterlockedExchange(&ring.ready,token);
    while(!stop.stop_requested() && ring.request==token){
        WaitForSingleObject(tick.get(),30);
        UINT32 frames; DWORD flags; BYTE* raw;
        auto result=input->GetBuffer(&raw,&frames,&flags,nullptr,nullptr);
        if(result==AUDCLNT_S_BUFFER_EMPTY)continue;
        check_hresult(result);
        auto data=reinterpret_cast<short*>(raw);
        for(unsigned i=0;i<frames;i++)ring.samples[n++%48000]=(flags&AUDCLNT_BUFFERFLAGS_SILENT)?0:
            short((int(data[i*2])+data[i*2+1])/2);
        input->ReleaseBuffer(frames);
        InterlockedExchange(&ring.written,LONG(n));
    }
    client->Stop();
}
static void audioWorker(std::stop_token stop,Sound* ring,DWORD pid) {
    try {
        winrt::init_apartment();
        LONG last=0;
        while(!stop.stop_requested()){
            LONG id=ring->request;
            if(id>0 && id!=last){
                last=id;
                try {streamSound(*ring,id,pid,stop);}
                catch(...){InterlockedExchange(&ring->ready,-id);}
            }
            Sleep(20);
        }
        winrt::uninit_apartment();
    }catch(...){InterlockedExchange(&ring->ready,LONG_MIN);}
}
