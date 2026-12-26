// Finding the game, reading a DLL's version, and whether the game is running.
#include "app.h"
#include <tlhelp32.h>

bool is_game_folder(const std::wstring &dir)
{
    return !dir.empty() && is_file(join_w(dir, GAME_EXE));
}

static void add_unique(std::vector<std::wstring> &v, const std::wstring &p_in)
{
    std::wstring p = normalize_dir(p_in);
    if (p.empty()) return;
    for (auto &x : v) if (same_path(x, p)) return;
    v.push_back(p);
}

static std::wstring reg_string(HKEY root, const wchar_t *sub, const wchar_t *name)
{
    wchar_t buf[2048];
    DWORD size = sizeof buf;
    if (RegGetValueW(root, sub, name, RRF_RT_REG_SZ | RRF_RT_REG_EXPAND_SZ, nullptr, buf, &size) != ERROR_SUCCESS) return std::wstring();
    std::wstring s = buf;
    for (auto &c : s) if (c == L'/') c = L'\\';
    return s;
}

static std::vector<std::wstring> steam_roots()
{
    std::vector<std::wstring> roots;
    add_unique(roots, reg_string(HKEY_CURRENT_USER, L"Software\\Valve\\Steam", L"SteamPath"));
    add_unique(roots, reg_string(HKEY_LOCAL_MACHINE, L"SOFTWARE\\WOW6432Node\\Valve\\Steam", L"InstallPath"));
    add_unique(roots, reg_string(HKEY_LOCAL_MACHINE, L"SOFTWARE\\Valve\\Steam", L"InstallPath"));
    add_unique(roots, L"C:\\Program Files (x86)\\Steam");
    add_unique(roots, L"C:\\Program Files\\Steam");
    return roots;
}

// The quoted value after each "key" in a Valve key-values file (libraryfolders.vdf, appmanifest_*.acf).
static std::vector<std::string> vdf_values(const std::string &text, const char *key)
{
    std::vector<std::string> out;
    std::string needle = std::string("\"") + key + "\"";
    size_t pos = 0;
    while ((pos = text.find(needle, pos)) != std::string::npos) {
        pos += needle.size();
        size_t q = pos;
        while (q < text.size() && (text[q] == ' ' || text[q] == '\t')) q++;
        if (q >= text.size() || text[q] != '"') continue;
        q++;
        std::string v;
        while (q < text.size() && text[q] != '"') {
            if (text[q] == '\\' && q + 1 < text.size()) { v += text[q + 1]; q += 2; continue; }
            v += text[q++];
        }
        out.push_back(v);
        pos = q;
    }
    return out;
}

std::vector<std::wstring> vdf_library_paths(const std::string &vdf)
{
    std::vector<std::wstring> out;
    for (auto &p : vdf_values(vdf, "path")) out.push_back(widen(p));
    return out;
}

std::vector<std::wstring> game_candidates()
{
    std::vector<std::wstring> out;
    for (auto &root : steam_roots()) {
        std::vector<std::wstring> libs;
        add_unique(libs, root);
        std::string vdf;
        if (read_whole(join_w(root, L"steamapps\\libraryfolders.vdf"), vdf))
            for (auto &p : vdf_library_paths(vdf)) add_unique(libs, p);
        for (auto &lib : libs) {
            std::wstring folder = GAME_DIR_DEFAULT;
            std::string acf;
            if (read_whole(join_w(lib, L"steamapps\\appmanifest_" STEAM_APPID L".acf"), acf)) {
                auto v = vdf_values(acf, "installdir");
                if (!v.empty() && !v[0].empty() && v[0].find_first_of("\\/:") == std::string::npos && v[0] != ".." && v[0] != ".") folder = widen(v[0]);
            }
            add_unique(out, join_w(join_w(lib, L"steamapps\\common"), folder));
        }
    }
    return out;
}

std::wstring detect_game(std::vector<std::wstring> *checked)
{
    for (auto &c : game_candidates()) {
        if (checked) checked->push_back(c);
        if (is_game_folder(c)) return canonical_case(c);
    }
    return std::wstring();
}

// A field of a DLL's version resource, read from its bytes so that a file inside the zip can be asked too. The
// resource holds each field as UTF-16: its name, a zero, zeros up to a four-byte boundary, then its value.
std::string version_field(const std::string &bytes, const wchar_t *field)
{
    std::wstring name = field;
    std::string needle((const char *)name.c_str(), (name.size() + 1) * sizeof(wchar_t));
    size_t pos = bytes.find(needle);
    if (pos == std::string::npos) return std::string();
    pos += needle.size();
    std::wstring value;
    auto at = [&](size_t i) { return (wchar_t)((unsigned char)bytes[i] | ((unsigned char)bytes[i + 1] << 8)); };
    if (pos + 1 < bytes.size() && at(pos) == 0) pos += 2;
    for (; pos + 1 < bytes.size() && at(pos) != 0 && value.size() < 200; pos += 2) value += at(pos);
    return narrow(value);
}

bool dll_is_jisei(const std::string &bytes) { return version_field(bytes, L"InternalName") == "Jisei.dll"; }

std::string dll_version(const std::string &bytes)
{
    std::string v = version_field(bytes, L"FileVersion");
    int dots = 0, parts[3];
    for (size_t i = 0; i < v.size(); i++) if (v[i] == '.' && ++dots == 3) { v.resize(i); break; }
    return parse_version(v, parts) ? v : std::string();
}

bool real_game_running()
{
    HANDLE snap = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
    if (snap == INVALID_HANDLE_VALUE) return false;
    PROCESSENTRY32W pe;
    pe.dwSize = sizeof pe;
    bool found = false;
    if (Process32FirstW(snap, &pe)) {
        do {
            if (_wcsicmp(pe.szExeFile, GAME_EXE) == 0) { found = true; break; }
        } while (Process32NextW(snap, &pe));
    }
    CloseHandle(snap);
    return found;
}

bool (*game_running)() = real_game_running;

std::wstring game_running_message(const std::wstring &verb)
{
    return GAME_TITLE L" is running. Close the game, then choose " + verb + L" again.";
}
