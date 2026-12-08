// WickRARShell.dll — menu do botão direito do Windows 11 para o WickRAR
// Copyright (c) 2026 WickSouth — Licença MIT
//
// Implementa IExplorerCommand: um item "WickRAR" com submenu (Abrir, Extrair aqui,
// Extrair para pasta, Adicionar ao arquivo...). É registrado pelo pacote "sparse"
// WickRAR.msix (veja package/AppxManifest.xml). Cada ação apenas inicia o WickRAR.exe
// que está na mesma pasta desta DLL.

#include <windows.h>
#include <shobjidl_core.h>
#include <shlwapi.h>
#include <wrl/implements.h>
#include <wrl/client.h>
#include <wrl/module.h>
#include <string>
#include <vector>

#pragma comment(lib, "shlwapi.lib")
#pragma comment(lib, "user32.lib")
#pragma comment(lib, "ole32.lib")
#pragma comment(lib, "shell32.lib")
#pragma comment(lib, "runtimeobject.lib")

using namespace Microsoft::WRL;

extern "C" IMAGE_DOS_HEADER __ImageBase;

namespace
{
    const wchar_t* const kArchiveExtensions[] = {
        L".rar", L".zip", L".7z", L".tar", L".gz", L".tgz", L".bz2", L".tbz2", L".tbz", L".xz", L".txz",
        L".lz", L".tlz", L".zst", L".001", L".iso", L".cab", L".wim", L".arj", L".lzh", L".lha", L".z",
        L".cpio", L".rpm", L".deb", L".zipx",
    };

    std::wstring ExePath()
    {
        wchar_t path[MAX_PATH * 4] = {};
        GetModuleFileNameW(reinterpret_cast<HMODULE>(&__ImageBase), path, ARRAYSIZE(path));
        PathRemoveFileSpecW(path);
        return std::wstring(path) + L"\\WickRAR.exe";
    }

    bool IsArchive(const std::wstring& path)
    {
        const DWORD attrs = GetFileAttributesW(path.c_str());
        if (attrs == INVALID_FILE_ATTRIBUTES || (attrs & FILE_ATTRIBUTE_DIRECTORY)) return false;
        const wchar_t* ext = PathFindExtensionW(path.c_str());
        for (const auto* e : kArchiveExtensions)
            if (_wcsicmp(ext, e) == 0) return true;
        return false;
    }

    std::vector<std::wstring> GetPaths(IShellItemArray* items)
    {
        std::vector<std::wstring> result;
        DWORD count = 0;
        if (!items || FAILED(items->GetCount(&count))) return result;
        for (DWORD i = 0; i < count; ++i)
        {
            ComPtr<IShellItem> item;
            if (FAILED(items->GetItemAt(i, &item))) continue;
            PWSTR path = nullptr;
            if (SUCCEEDED(item->GetDisplayName(SIGDN_FILESYSPATH, &path)) && path)
            {
                result.emplace_back(path);
                CoTaskMemFree(path);
            }
        }
        return result;
    }

    // Coloca entre aspas; uma "\" final dobrada para não escapar a aspa (ex.: "C:\\").
    std::wstring Quote(const std::wstring& s)
    {
        std::wstring q = L"\"" + s;
        if (!s.empty() && s.back() == L'\\') q += L'\\';
        return q + L"\"";
    }

    void Launch(const std::wstring& args)
    {
        const std::wstring exe = ExePath();
        std::wstring cmd = Quote(exe) + L" " + args;
        STARTUPINFOW si = { sizeof(si) };
        PROCESS_INFORMATION pi = {};
        AllowSetForegroundWindow(ASFW_ANY);
        if (CreateProcessW(exe.c_str(), cmd.data(), nullptr, nullptr, FALSE, 0, nullptr, nullptr, &si, &pi))
        {
            CloseHandle(pi.hThread);
            CloseHandle(pi.hProcess);
        }
    }

    enum class Action { Open, ExtractHere, ExtractFolder, Add };

    // ------------------------------------------------------------------ item do submenu

    class SubCommand : public RuntimeClass<RuntimeClassFlags<ClassicCom>, IExplorerCommand>
    {
    public:
        explicit SubCommand(Action action) : m_action(action) {}

        IFACEMETHODIMP GetTitle(IShellItemArray*, PWSTR* name) override
        {
            const wchar_t* title = L"";
            switch (m_action)
            {
            case Action::Open:          title = L"Abrir com WickRAR"; break;
            case Action::ExtractHere:   title = L"Extrair aqui"; break;
            case Action::ExtractFolder: title = L"Extrair para pasta com o nome do arquivo"; break;
            case Action::Add:           title = L"Adicionar ao arquivo..."; break;
            }
            return SHStrDupW(title, name);
        }

        IFACEMETHODIMP GetIcon(IShellItemArray*, PWSTR* icon) override { *icon = nullptr; return E_NOTIMPL; }
        IFACEMETHODIMP GetToolTip(IShellItemArray*, PWSTR* tip) override { *tip = nullptr; return E_NOTIMPL; }
        IFACEMETHODIMP GetCanonicalName(GUID* guid) override { *guid = GUID_NULL; return S_OK; }
        IFACEMETHODIMP GetFlags(EXPCMDFLAGS* flags) override { *flags = ECF_DEFAULT; return S_OK; }
        IFACEMETHODIMP EnumSubCommands(IEnumExplorerCommand** e) override { *e = nullptr; return E_NOTIMPL; }

        IFACEMETHODIMP GetState(IShellItemArray* items, BOOL, EXPCMDSTATE* state) override
        {
            *state = ECS_ENABLED;
            if (items && m_action != Action::Add)
            {
                const auto paths = GetPaths(items);
                size_t archives = 0;
                for (const auto& p : paths) if (IsArchive(p)) ++archives;
                if (archives == 0 || (m_action == Action::Open && paths.size() != 1)) *state = ECS_HIDDEN;
            }
            return S_OK;
        }

        IFACEMETHODIMP Invoke(IShellItemArray* items, IBindCtx*) override
        {
            const auto paths = GetPaths(items);
            if (paths.empty()) return S_OK;

            switch (m_action)
            {
            case Action::Open:
                if (IsArchive(paths[0])) Launch(Quote(paths[0]));
                break;
            case Action::ExtractHere:
            case Action::ExtractFolder:
                for (const auto& p : paths)
                    if (IsArchive(p))
                        Launch((m_action == Action::ExtractHere ? L"--extract-here " : L"--extract-folder ") + Quote(p));
                break;
            case Action::Add:
            {
                std::wstring args = L"--add";
                for (const auto& p : paths) args += L" " + Quote(p);
                Launch(args);
                break;
            }
            }
            return S_OK;
        }

    private:
        Action m_action;
    };

    // ------------------------------------------------------------------ lista do submenu

    class SubCommandList : public RuntimeClass<RuntimeClassFlags<ClassicCom>, IEnumExplorerCommand>
    {
    public:
        void Add(Action a) { m_items.push_back(Make<SubCommand>(a)); }

        IFACEMETHODIMP Next(ULONG count, IExplorerCommand** out, ULONG* fetched) override
        {
            ULONG n = 0;
            while (n < count && m_pos < m_items.size())
                m_items[m_pos++].CopyTo(&out[n++]);
            if (fetched) *fetched = n;
            return n == count ? S_OK : S_FALSE;
        }

        IFACEMETHODIMP Skip(ULONG count) override { m_pos = (std::min)(m_items.size(), m_pos + count); return S_OK; }
        IFACEMETHODIMP Reset() override { m_pos = 0; return S_OK; }
        IFACEMETHODIMP Clone(IEnumExplorerCommand** out) override { *out = nullptr; return E_NOTIMPL; }

    private:
        std::vector<ComPtr<IExplorerCommand>> m_items;
        size_t m_pos = 0;
    };
}

// ------------------------------------------------------------------ item principal "WickRAR"

class __declspec(uuid("CB2CCBB2-5AE0-4D5B-B31A-040AACD072C4")) WickRARCommand
    : public RuntimeClass<RuntimeClassFlags<ClassicCom>, IExplorerCommand, IObjectWithSite>
{
public:
    IFACEMETHODIMP GetTitle(IShellItemArray*, PWSTR* name) override { return SHStrDupW(L"WickRAR", name); }

    IFACEMETHODIMP GetIcon(IShellItemArray*, PWSTR* icon) override
    {
        return SHStrDupW((ExePath() + L",0").c_str(), icon);
    }

    IFACEMETHODIMP GetToolTip(IShellItemArray*, PWSTR* tip) override { *tip = nullptr; return E_NOTIMPL; }
    IFACEMETHODIMP GetCanonicalName(GUID* guid) override { *guid = __uuidof(WickRARCommand); return S_OK; }
    IFACEMETHODIMP GetFlags(EXPCMDFLAGS* flags) override { *flags = ECF_HASSUBCOMMANDS; return S_OK; }
    IFACEMETHODIMP Invoke(IShellItemArray*, IBindCtx*) override { return E_NOTIMPL; }

    IFACEMETHODIMP GetState(IShellItemArray* items, BOOL, EXPCMDSTATE* state) override
    {
        // Lembra o que está selecionado para montar o submenu só com as opções que fazem sentido.
        const auto paths = GetPaths(items);
        m_archives = 0;
        for (const auto& p : paths) if (IsArchive(p)) ++m_archives;
        m_count = paths.size();
        *state = paths.empty() && items ? ECS_HIDDEN : ECS_ENABLED;
        return S_OK;
    }

    IFACEMETHODIMP EnumSubCommands(IEnumExplorerCommand** out) override
    {
        auto list = Make<SubCommandList>();
        if (m_archives == 1 && m_count == 1) list->Add(Action::Open);
        if (m_archives > 0)
        {
            list->Add(Action::ExtractHere);
            list->Add(Action::ExtractFolder);
        }
        list->Add(Action::Add);
        return list.CopyTo(out);
    }

    IFACEMETHODIMP SetSite(IUnknown* site) override { m_site = site; return S_OK; }
    IFACEMETHODIMP GetSite(REFIID riid, void** site) override { return m_site.CopyTo(riid, site); }

private:
    ComPtr<IUnknown> m_site;
    size_t m_archives = 0;
    size_t m_count = 0;
};

CoCreatableClass(WickRARCommand)

STDAPI DllGetClassObject(_In_ REFCLSID rclsid, _In_ REFIID riid, _Outptr_ LPVOID* ppv)
{
    return Module<InProc>::GetModule().GetClassObject(rclsid, riid, ppv);
}

STDAPI DllCanUnloadNow()
{
    return Module<InProc>::GetModule().GetObjectCount() == 0 ? S_OK : S_FALSE;
}

BOOL APIENTRY DllMain(HMODULE module, DWORD reason, LPVOID)
{
    if (reason == DLL_PROCESS_ATTACH) DisableThreadLibraryCalls(module);
    return TRUE;
}
