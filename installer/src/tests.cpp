// The test modes. Both work only in fake game folders they make under the folder they are given: a folder named
// "Shogun Showdown" holding a dummy ShogunShowdown.exe and UnityPlayer.dll, which must never be touched.
//
//   --selftest <dir> [--zip <release zip>]   offline: zips built here, every install path, every refusal
//   --livetest <dir>                         online: the latest GitHub release and the one before it
//
// The report goes to <dir>\selftest-report.txt or <dir>\livetest-report.txt, and to the console when there is one.
// The exit code is 0 when everything passed.
#include "app.h"
#include "../third_party/miniz/miniz.h"
#include <winhttp.h>
#include <aclapi.h>
#include <algorithm>
#include <cstdio>
#include <cstring>

namespace {

struct Report {
    std::wstring file;
    std::string text;
    int pass = 0, fail = 0;
    HANDLE out = nullptr;

    void open(const std::wstring &path)
    {
        file = path;
        out = GetStdHandle(STD_OUTPUT_HANDLE);
        if (out == INVALID_HANDLE_VALUE || out == nullptr || GetFileType(out) == FILE_TYPE_UNKNOWN) {
            out = nullptr;
            if (AttachConsole(ATTACH_PARENT_PROCESS)) {
                out = CreateFileW(L"CONOUT$", GENERIC_WRITE, FILE_SHARE_WRITE, nullptr, OPEN_EXISTING, 0, nullptr);
                if (out == INVALID_HANDLE_VALUE) out = nullptr;
            }
        }
    }
    void line(const std::string &s)
    {
        text += s + "\r\n";
        if (out) {
            std::string t = s + "\r\n";
            DWORD n = 0;
            WriteFile(out, t.data(), (DWORD)t.size(), &n, nullptr);
        }
    }
    void wline(const std::wstring &s) { line(narrow(s)); }
    bool check(bool ok, const std::string &what)
    {
        (ok ? pass : fail)++;
        line(std::string(ok ? "  pass  " : "  FAIL  ") + what);
        return ok;
    }
    int finish()
    {
        line("");
        line(std::to_string(pass) + " passed, " + std::to_string(fail) + " failed.");
        if (!file.empty()) write_whole(file, text);
        return fail ? 1 : 0;
    }
};

Report rep;

bool never_running() { return false; }
bool always_running() { return true; }

// Denies (or stops denying) the current user writes in a fake game folder and everything in it: the case in which
// the window offers to restart as administrator.
bool deny_writes(const std::wstring &dir, bool on)
{
    HANDLE tok = nullptr;
    if (!OpenProcessToken(GetCurrentProcess(), TOKEN_QUERY, &tok)) return false;
    DWORD n = 0;
    GetTokenInformation(tok, TokenUser, nullptr, 0, &n);
    std::vector<BYTE> buf(n);
    bool ok = GetTokenInformation(tok, TokenUser, buf.data(), n, &n) != 0;
    CloseHandle(tok);
    if (!ok) return false;
    PSID sid = ((TOKEN_USER *)buf.data())->User.Sid;
    PACL old = nullptr, acl = nullptr;
    PSECURITY_DESCRIPTOR sd = nullptr;
    if (GetNamedSecurityInfoW(dir.c_str(), SE_FILE_OBJECT, DACL_SECURITY_INFORMATION, nullptr, nullptr, &old, nullptr, &sd) != ERROR_SUCCESS) return false;
    if (on) {
        EXPLICIT_ACCESSW ea = {};
        ea.grfAccessPermissions = FILE_WRITE_DATA | FILE_APPEND_DATA | FILE_WRITE_EA | DELETE | FILE_DELETE_CHILD;
        ea.grfAccessMode = DENY_ACCESS;
        ea.grfInheritance = SUB_CONTAINERS_AND_OBJECTS_INHERIT;
        ea.Trustee.TrusteeForm = TRUSTEE_IS_SID;
        ea.Trustee.TrusteeType = TRUSTEE_IS_USER;
        ea.Trustee.ptstrName = (LPWSTR)sid;
        ok = SetEntriesInAclW(1, &ea, old, &acl) == ERROR_SUCCESS &&
             SetNamedSecurityInfoW((LPWSTR)dir.c_str(), SE_FILE_OBJECT, DACL_SECURITY_INFORMATION, nullptr, nullptr, acl, nullptr) == ERROR_SUCCESS;
        if (acl) LocalFree(acl);
    } else {
        // REVOKE_ACCESS removes only allow entries, so the deny entry this test added is deleted by hand
        ACL_SIZE_INFORMATION info = {};
        ok = old && GetAclInformation(old, &info, sizeof info, AclSizeInformation);
        for (int i = (int)info.AceCount - 1; ok && i >= 0; i--) {
            ACE_HEADER *h = nullptr;
            if (!GetAce(old, i, (void **)&h)) continue;
            if (h->AceType == ACCESS_DENIED_ACE_TYPE && !(h->AceFlags & INHERITED_ACE) && EqualSid(sid, &((ACCESS_DENIED_ACE *)h)->SidStart))
                DeleteAce(old, i);
        }
        ok = ok && SetNamedSecurityInfoW((LPWSTR)dir.c_str(), SE_FILE_OBJECT, DACL_SECURITY_INFORMATION, nullptr, nullptr, old, nullptr) == ERROR_SUCCESS;
    }
    if (sd) LocalFree(sd);
    return ok;
}

LogFn logger()
{
    return [](const std::wstring &s) {
        std::wstring t = s;
        for (auto &c : t) if (c == L'\n' || c == L'\r') c = L' ';
        rep.line("        | " + narrow(t));
    };
}

std::string slurp(const std::wstring &p)
{
    std::string s;
    read_whole(p, s);
    return s;
}

// Every file (with its hash) and folder below dir, sorted: two equal snapshots mean nothing changed.
void tree_walk(const std::wstring &abs, const std::string &rel, std::vector<std::string> &out)
{
    WIN32_FIND_DATAW fd;
    HANDLE h = FindFirstFileW(long_path(join_w(abs, L"*")).c_str(), &fd);
    if (h == INVALID_HANDLE_VALUE) return;
    do {
        std::wstring n = fd.cFileName;
        if (n == L"." || n == L"..") continue;
        std::string r = rel.empty() ? narrow(n) : rel + "/" + narrow(n);
        if (fd.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) {
            out.push_back(r + "/");
            tree_walk(join_w(abs, n), r, out);
        } else {
            out.push_back(r + " " + sha256_hex(slurp(join_w(abs, n))).substr(0, 16));
        }
    } while (FindNextFileW(h, &fd));
    FindClose(h);
}

std::string tree(const std::wstring &dir)
{
    std::vector<std::string> v;
    tree_walk(dir, "", v);
    std::sort(v.begin(), v.end());
    std::string s;
    for (auto &x : v) s += x + "\n";
    return s;
}

typedef std::vector<std::pair<std::string, std::string>> Entries;

std::string make_zip(const Entries &entries, mz_uint level = MZ_DEFAULT_LEVEL)
{
    mz_zip_archive z;
    memset(&z, 0, sizeof z);
    if (!mz_zip_writer_init_heap(&z, 0, 0)) return std::string();
    for (auto &e : entries) mz_zip_writer_add_mem(&z, e.first.c_str(), e.second.data(), e.second.size(), level);
    void *buf = nullptr;
    size_t size = 0;
    std::string out;
    if (mz_zip_writer_finalize_heap_archive(&z, &buf, &size)) out.assign((const char *)buf, size);
    if (buf) mz_free(buf);
    mz_zip_writer_end(&z);
    return out;
}

// A zip holding a name the zip writer refuses to write: written under a placeholder of the same length, then
// the placeholder is swapped for the real name in both the local header and the central directory.
std::string make_bad_zip(const Entries &good, const std::string &bad_name)
{
    std::string placeholder(bad_name.size(), 'q');
    Entries e = good;
    e.push_back({ placeholder, "payload that must never be written" });
    std::string z = make_zip(e, 0);
    size_t at = 0;
    int swapped = 0;
    while ((at = z.find(placeholder, at)) != std::string::npos) { z.replace(at, placeholder.size(), bad_name); at += bad_name.size(); swapped++; }
    return swapped == 2 ? z : std::string();
}

std::string wide(const std::wstring &s) { return std::string((const char *)s.c_str(), (s.size() + 1) * sizeof(wchar_t)); }

// A stand-in for a DLL: a version resource's fields laid out as in a real one, name, zero, padding, value.
std::string fake_dll(const std::wstring &file, const std::wstring &ver, const std::string &salt)
{
    std::string d = "MZ fake " + salt;
    d.append(40, '\0');
    if (!ver.empty()) { d += wide(L"FileVersion"); d.append(2, '\0'); d += wide(ver); }   // 11 letters and a zero: padded
    d += wide(L"InternalName"); d.append(2, '\0'); d += wide(file);
    d.append(40, '\0');
    return d;
}
std::string fake_jisei(const std::wstring &ver, const std::string &salt) { return fake_dll(L"Jisei.dll", ver, salt); }

std::wstring make_game(const std::wstring &base, const std::wstring &name)
{
    std::wstring root = join_w(base, name);
    remove_tree(root);
    std::wstring g = join_w(root, GAME_DIR_DEFAULT);
    make_dirs(g);
    write_whole(join_w(g, GAME_EXE), "dummy ShogunShowdown.exe for the installer tests; not the game");
    write_whole(join_w(g, L"UnityPlayer.dll"), "dummy engine library: the installer must never touch it");
    return g;
}

Package pkg_of(const std::string &zip, const std::string &version)
{
    Package p;
    p.data = zip;
    p.version = version;
    p.name = "Jisei-" + version + ".zip";
    p.source = "self-test";
    p.expected_sha256 = sha256_hex(zip);
    p.from_github = true;
    return p;
}

void put(const std::wstring &g, const std::string &rel, const std::string &data)
{
    std::wstring p = join(g, rel);
    make_dirs(parent_of(p));
    write_whole(p, data);
}

bool has_text(const std::wstring &hay, const wchar_t *needle) { return hay.find(needle) != std::wstring::npos; }

const char SETTINGS[] = "[Speech]\nFacingOnMove = false\n";
void user_data(const std::wstring &g) { put(g, SETTINGS_REL, SETTINGS); }
bool settings_kept(const std::wstring &g) { return slurp(join(g, SETTINGS_REL)) == SETTINGS; }

bool files_match(const std::wstring &g, const Entries &e)
{
    for (auto &f : e) if (slurp(join(g, f.first)) != f.second || !is_file(join(g, f.first))) return false;
    return true;
}

bool game_untouched(const std::wstring &g)
{
    return slurp(join_w(g, GAME_EXE)) == "dummy ShogunShowdown.exe for the installer tests; not the game" &&
           slurp(join_w(g, L"UnityPlayer.dll")) == "dummy engine library: the installer must never touch it";
}

// The work folder must not be, or be inside, a folder holding ShogunShowdown.exe: tests only ever touch fake games.
bool inside_real_game(const std::wstring &dir)
{
    for (std::wstring d = dir; !d.empty(); ) {
        if (is_game_folder(d)) return true;
        std::wstring up = parent_of(d);
        if (up == d || up.size() < 3) break;
        d = up;
    }
    return false;
}

int refuse(const std::wstring &dir, const wchar_t *name)
{
    rep.open(L"");
    rep.line("Refused: " + narrow(dir) + " is, or is inside, a folder holding ShogunShowdown.exe. Give the tests a separate work folder.");
    MessageBoxW(nullptr, (dir + L" is, or is inside, a folder holding ShogunShowdown.exe.\n\nThe " + name +
                          L" works only in fake game folders. Give it a separate work folder.").c_str(),
                L"Jisei Installer", MB_OK | MB_ICONERROR);
    return 2;
}

} // namespace

int run_selftest(const std::wstring &dir_in, const std::wstring &real_zip)
{
    if (inside_real_game(normalize_dir(dir_in))) return refuse(normalize_dir(dir_in), L"self-test");
    std::wstring base = join_w(normalize_dir(dir_in), L"selftest");
    make_dirs(base);
    rep.open(join_w(normalize_dir(dir_in), L"selftest-report.txt"));
    rep.line("Jisei Installer " INSTALLER_VERSION " self-test, offline, in " + narrow(base));
    rep.line(std::string("(The real game running right now: ") + (real_game_running() ? "yes" : "no") +
             ". These tests replace that check with a stand-in, so they don't depend on it.)");
    game_running = never_running;

    const std::string DLL = DLL_REL, MOD = MOD_DIR "/";
    auto loader = [](const std::wstring &ver, const std::string &salt) {
        return Entries {
            { "winhttp.dll", "doorstop " + salt },
            { "doorstop_config.ini", "enabled = true\n" },
            { ".doorstop_version", "4.5.0" },
            { LOADER_DLL_REL, fake_dll(L"BepInEx.dll", ver, salt) },
            { "BepInEx/core/BepInEx.Preloader.dll", "preloader " + salt },
            { "BepInEx/core/0Harmony.dll", "harmony " + salt },
            { "BepInEx/core/0Harmony.xml", "harmony notes" },
        };
    };
    auto with = [](Entries a, const Entries &b) { a.insert(a.end(), b.begin(), b.end()); return a; };
    auto put_all = [](const std::wstring &g, const Entries &e) { for (auto &f : e) put(g, f.first, f.second); };
    const Entries mod1 = {
        { DLL, fake_jisei(L"1.0.0.0", "v1") }, { MOD + "prism.dll", "prism.dll bytes" }, { MOD + "LICENSE", "MIT licence" },
        { MOD + "old-notes.txt", "a file 1.1.0 no longer ships" }, { MOD + "licenses/prism/NOTICE", "notice" },
    };
    const Entries mod2 = {
        { DLL, fake_jisei(L"1.1.0.0", "v2") }, { MOD + "prism.dll", "prism.dll bytes" }, { MOD + "LICENSE", "MIT licence" },
        { MOD + "licenses/prism/NOTICE", "notice" },
    };
    const Entries load1 = loader(L"5.4.23.5", "a"), load2 = loader(L"5.4.24.0", "b");
    const Entries v1 = with(load1, mod1), v2 = with(load2, mod2);
    const std::string z1 = make_zip(v1), z2 = make_zip(v2);
    const Package p1 = pkg_of(z1, "1.0.0"), p2 = pkg_of(z2, "1.1.0");
    LogFn log = logger();
    Outcome o;
    Record rec;
    std::wstring problem;

    // ---------------------------------------------------------------- units
    rep.line("");
    rep.line("Names and versions");
    {
        std::string r;
        rep.check(safe_rel_path("Jisei/licenses/prism/NOTICE", r) && r == "Jisei/licenses/prism/NOTICE", "a nested name is accepted");
        rep.check(safe_rel_path("Jisei\\README.md", r) && r == "Jisei/README.md", "backslashes become forward slashes");
        const char *bad[] = { "../evil.dll", "..\\evil.dll", "a/../../evil.dll", "/evil.dll", "\\evil.dll", "C:/evil.dll", "C:evil.dll",
                              "winhttp.dll:stream", "CON", "aux.txt", "evil.dll.", "evil.dll ", "a//b", "./winhttp.dll", "" };
        bool all = true;
        for (auto b : bad) if (safe_rel_path(b, r)) { all = false; rep.line(std::string("        accepted: ") + b); }
        rep.check(all, "every unsafe name is rejected (.., absolute, drive, stream, device, trailing dot or space, empty part)");
        rep.check(dll_version(fake_jisei(L"0.9.5.0", "x")) == "0.9.5" && dll_is_jisei(fake_jisei(L"0.9.5.0", "x")), "Jisei.dll's name and version are read");
        rep.check(dll_version(fake_jisei(L"", "x")).empty() && dll_is_jisei(fake_jisei(L"", "x")), "no version: unknown, still Jisei");
        rep.check(!dll_is_jisei(fake_dll(L"Other.dll", L"1.0.0.0", "x")) && !dll_is_jisei("no resource"), "another DLL is not Jisei");
        rep.check(version_field(load1[3].second, L"FileVersion") == "5.4.23.5", "the loader's version is read whole");
        rep.check(is_user_data_name("BepInEx/config/jisei.cfg") && is_user_data_name("bepinex/config/JISEI.cfg") &&
                  !is_user_data_name("BepInEx/config/BepInEx.cfg") && !is_user_data_name("jisei.cfg"), "the settings file is recognised, nothing else");
        const char *vdf =
            "\"libraryfolders\"\n{\n\t\"0\"\n\t{\n\t\t\"path\"\t\t\"C:\\\\Program Files (x86)\\\\Steam\"\n\t\t\"label\"\t\t\"\"\n"
            "\t\t\"apps\"\n\t\t{\n\t\t\t\"228980\"\t\t\"1\"\n\t\t}\n\t}\n\t\"1\"\n\t{\n\t\t\"path\"\t\t\"D:\\\\SteamLibrary\"\n"
            "\t\t\"apps\"\n\t\t{\n\t\t\t\"2084000\"\t\t\"188537532\"\n\t\t}\n\t}\n}\n";
        auto libs = vdf_library_paths(vdf);
        rep.check(libs.size() == 2 && libs[0] == L"C:\\Program Files (x86)\\Steam" && libs[1] == L"D:\\SteamLibrary",
                  "libraryfolders.vdf with two libraries gives both paths, D:\\SteamLibrary included");
        rep.check(compare_versions("0.9.10", "0.9.9") > 0 && compare_versions("0.9.6", "v0.9.6") == 0 && compare_versions("1.0.0", "0.99.99") > 0,
                  "versions compare by number");
    }

    rep.line("");
    rep.line("GitHub's release list");
    {
        const char *json =
            "[{\"tag_name\":\"v0.9.7\",\"name\":\"draft\",\"draft\":true,\"prerelease\":false,\"body\":\"x\",\"assets\":[{\"name\":\"Jisei-0.9.7.zip\",\"browser_download_url\":\"https://x/7\",\"digest\":\"sha256:" "aa\",\"size\":1}]},"
            "{\"tag_name\":\"v0.9.6-beta\",\"prerelease\":true,\"assets\":[]},"
            "{\"tag_name\":\"v0.9.6\",\"name\":\"Jisei 0.9.6\",\"draft\":false,\"prerelease\":false,\"published_at\":\"2026-12-05T17:48:12Z\","
            "\"body\":\"**Skills**\\r\\n- Entering a skill\\u2019s box reads `levels`.\",\"assets\":[{\"name\":\"Jisei-0.9.6.zip\","
            "\"browser_download_url\":\"https://github.com/x/Jisei-0.9.6.zip\",\"digest\":\"sha256:EFD6671E03BF3E665B75C39C126EE759D688ED7D1DEF208466721344A6DB05E8\",\"size\":887261}]},"
            "{\"tag_name\":\"v0.9.5\",\"prerelease\":false,\"published_at\":\"2026-12-04T19:57:09Z\",\"body\":\"five\",\"assets\":[{\"name\":\"Jisei-0.9.5.zip\",\"browser_download_url\":\"https://x/5\",\"size\":3}]},"
            "{\"tag_name\":\"v0.9.1\",\"prerelease\":false,\"body\":\"one\",\"assets\":[{\"name\":\"Jisei-0.9.1.zip\",\"browser_download_url\":\"https://x/1\",\"size\":3}]},"
            "{\"tag_name\":\"v0.9.0\",\"prerelease\":false,\"body\":\"zero\",\"assets\":[{\"name\":\"source.zip\",\"browser_download_url\":\"https://x/s\",\"size\":3}]}]";
        std::vector<Release> list;
        bool parsed = parse_releases(json, list);
        rep.check(parsed && list.size() == 5, "the list parses (a tag that isn't a plain version is skipped)");
        const Release *latest = latest_of(list);
        rep.check(latest && latest->version == "0.9.6", "the latest is the highest version that is not a draft or pre-release and has a zip");
        rep.check(latest && latest->asset_sha256 == "efd6671e03bf3e665b75c39c126ee759d688ed7d1def208466721344a6db05e8", "the asset digest is read (sha256:, any case)");
        auto between = notes_between(list, "0.9.1", "0.9.6");
        rep.check(between.size() == 2 && between[0]->version == "0.9.5" && between[1]->version == "0.9.6", "notes between 0.9.1 and 0.9.6: 0.9.5 then 0.9.6");
        auto only = notes_between(list, "", "0.9.6");
        rep.check(only.size() == 1 && only[0]->version == "0.9.6", "with no installed version, only the latest notes");
        std::wstring text = notes_text(only);
        rep.check(text.find(L"**") == std::wstring::npos && text.find(L"`") == std::wstring::npos && has_text(text, L"Skills\r\n- Entering a skill\u2019s box reads levels.") &&
                  has_text(text, L"Version 0.9.6, released 2026-12-05"), "notes become plain lines (no ** or backticks, \\u escapes decoded, CRLF)");
        Json j;
        rep.check(!json_parse("[1,2", j) && !json_parse("{\"a\":}", j) && json_parse(" {\"a\":[true,null,-1.5e2,\"\\\"\"]} ", j), "the JSON reader rejects broken text and reads good text");
    }

    rep.line("");
    rep.line("Plain words for network trouble");
    {
        HttpReply offline = http_get(L"https://jisei-selftest.invalid/releases", true, 1024);
        Outcome c = classify_reply(offline);
        rep.check(c.err == Err::Offline && has_text(c.message, L"Could not reach GitHub. Check that you are connected to the internet"),
                  "an address that can't be reached: \"" + narrow(c.message) + "\"");
        HttpReply limited;
        limited.status = 403;
        limited.remaining = "0";
        limited.reset = "1796465023";
        c = classify_reply(limited);
        rep.check(c.err == Err::RateLimit && has_text(c.message, L"Try again after "), "the hourly limit: \"" + narrow(c.message) + "\"");
        HttpReply busy;
        busy.status = 429;
        busy.retry_after = "60";
        c = classify_reply(busy);
        rep.check(c.err == Err::RateLimit && has_text(c.message, L"Try again after "), "too many requests (429, Retry-After)");
        HttpReply plain403;
        plain403.status = 403;
        plain403.remaining = "41";
        rep.check(classify_reply(plain403).err == Err::Http, "a 403 that is not the limit is not called the limit");
        HttpReply broken;
        broken.status = 500;
        c = classify_reply(broken);
        rep.check(c.err == Err::Http && has_text(c.message, L"HTTP 500"), "a server error: \"" + narrow(c.message) + "\"");
        HttpReply tls;
        tls.winerr = ERROR_WINHTTP_SECURE_FAILURE;
        c = classify_reply(tls);
        rep.check(c.err == Err::Offline && has_text(c.message, L"secure connection"), "a failed secure connection: \"" + narrow(c.message) + "\"");
    }

    // ---------------------------------------------------------------- installs
    auto title = [&](const char *t) { rep.line(""); rep.line(t); };
    title("Fresh install: no loader there");
    std::wstring g = make_game(base, L"fresh");
    std::string clean = tree(g), before;
    o = install_package(g, p1, log);
    rep.check(o.ok(), "installs: " + narrow(o.message));
    rep.check(files_match(g, v1), "Jisei and the loader are in place, byte for byte");
    rep.check(record_read(g, rec, &problem) && rec.version == "1.0.0" && rec.loader && rec.files.size() == v1.size() && rec.asset_sha256 == sha256_hex(z1),
              "the record lists the version, the zip's hash, every file, and that the loader was added");
    rep.check(!is_dir(join(g, BACKUPS_REL)) && game_untouched(g), "nothing was backed up; the game's own files are untouched");
    {
        State st = read_state(g);
        rep.check(st.kind == Kind::Managed && st.version == "1.0.0" && st.loader_version == "5.4.23.5" && st.missing.empty() && st.changed.empty(), "it reads back as installed, 1.0.0");
    }
    title("Update: Jisei and the loader this installer added; read-only files; settings kept");
    user_data(g);
    SetFileAttributesW(long_path(join(g, MOD + "LICENSE")).c_str(), FILE_ATTRIBUTE_READONLY);
    o = install_package(g, p2, log);
    rep.check(o.ok() && files_match(g, v2), "updates both: " + narrow(o.message));
    rep.check(!is_file(join(g, MOD + "old-notes.txt")), "the file 1.1.0 no longer ships is removed");
    rep.check(record_read(g, rec, &problem) && rec.version == "1.1.0" && rec.loader && rec.files.size() == v2.size(), "the record says 1.1.0");
    rep.check(settings_kept(g) && !is_dir(join(g, BACKUPS_REL)) && game_untouched(g), "the settings are the same; no copies are left");
    o = install_package(g, p2, log);
    rep.check(o.ok() && files_match(g, v2) && settings_kept(g), "a reinstall of the same version works");
    remove_file(join(g, "winhttp.dll"));
    rep.check(read_state(g).missing.size() == 1 && install_package(g, p2, log).ok() && files_match(g, v2), "a reinstall puts back a missing loader file");
    put(g, "doorstop_config.ini", "enabled = true\nmine = 1\n");
    rep.check(read_state(g).changed.empty(), "an edited doorstop_config.ini does not count as damage");
    o = install_package(g, p2, log);
    rep.check(o.ok() && slurp(join(g, "doorstop_config.ini")) == "enabled = true\nmine = 1\n", "an edited doorstop_config.ini is left as it is");
    o = install_package(g, p2, log);
    rep.check(o.ok() && slurp(join(g, "doorstop_config.ini")) == "enabled = true\nmine = 1\n", "and again the next time");

    title("Uninstall: the loader was added by this installer");
    put(g, "BepInEx/LogOutput.log", "log"); put(g, "BepInEx/config/BepInEx.cfg", "cfg"); put(g, "BepInEx/cache/x.dat", "cache");
    make_dirs(join(g, "BepInEx/patchers"));
    o = uninstall_mod(g, false, log);
    rep.check(o.ok() && has_text(o.message, L"removed too"), "uninstalls: " + narrow(o.message));
    rep.check(settings_kept(g) && list_files_rel(g, "BepInEx").size() == 1 && !is_file(join(g, "winhttp.dll")), "only the settings are left");
    rep.check(read_state(g).kind == Kind::None, "Jisei reads as not installed");
    o = uninstall_mod(g, true, log);
    rep.check(o.ok() && !is_file(join(g, SETTINGS_REL)), "the leftover settings can be removed afterwards");
    g = make_game(base, L"uninstall-all");
    install_package(g, p1, log);
    user_data(g);
    o = uninstall_mod(g, true, log);
    rep.check(o.ok() && tree(g) == clean, "removing the settings too leaves the folder exactly as before");

    title("BepInEx 5 already there, with another mod");
    const Entries other = { { "BepInEx/plugins/Other/Other.dll", "another mod" }, { "BepInEx/config/BepInEx.cfg", "their settings" } };
    struct { const wchar_t *name; Entries there; const char *what; } hosts[] = {
        { L"host-same", load1, "the same version" }, { L"host-older", loader(L"5.4.21.0", "old"), "an older version" }, { L"host-newer", loader(L"5.4.30.0", "new"), "a newer version" } };
    for (auto &h : hosts) {
        g = make_game(base, h.name);
        put_all(g, h.there); put_all(g, other);
        before = tree(g);
        o = install_package(g, p1, log);
        rep.check(o.ok() && files_match(g, mod1) && files_match(g, h.there) && files_match(g, other), std::string(h.what) + ": only Jisei is added: " + narrow(o.message));
        rep.check(record_read(g, rec, &problem) && !rec.loader && rec.files.size() == mod1.size(), "the record does not claim the loader");
        o = install_package(g, p2, log);
        rep.check(o.ok() && files_match(g, mod2) && files_match(g, h.there), "an update leaves the loader alone too");
        o = uninstall_mod(g, true, log);
        rep.check(o.ok() && tree(g) == before && has_text(o.message, L"didn't add it"), "uninstall leaves everything else exactly as it was: " + narrow(o.message));
    }

    title("Loader kept on uninstall");
    g = make_game(base, L"other-came-later");
    install_package(g, p1, log);
    put_all(g, other);
    o = uninstall_mod(g, false, log);
    rep.check(o.ok() && files_match(g, load1) && files_match(g, other) && !is_dir(join(g, MOD_DIR)) && has_text(o.message, L"other mods"), "another mod came later: " + narrow(o.message));
    g = make_game(base, L"patcher-came-later");
    install_package(g, p1, log);
    put(g, "BepInEx/patchers/p.dll", "a patcher");
    o = uninstall_mod(g, false, log);
    rep.check(o.ok() && files_match(g, load1), "so does a patcher");
    g = make_game(base, L"loader-replaced");
    install_package(g, p1, log);
    const Entries newer = loader(L"5.4.30.0", "by the player");
    put_all(g, newer);
    o = install_package(g, p2, log);
    rep.check(o.ok() && files_match(g, newer) && files_match(g, mod2) && record_read(g, rec, &problem) && !rec.loader, "a loader the player replaced is not overwritten, and is theirs from then on");
    o = uninstall_mod(g, false, log);
    rep.check(o.ok() && files_match(g, newer), "and stays on uninstall: " + narrow(o.message));

    title("Loader half there");
    g = make_game(base, L"half-same");
    put_all(g, load1);
    remove_file(join(g, "winhttp.dll"));
    o = install_package(g, p1, log);
    rep.check(o.ok() && files_match(g, v1) && record_read(g, rec, &problem) && !rec.loader, "same version: the missing file is filled in, and the loader isn't claimed");
    g = make_game(base, L"leftover-config");
    put(g, "BepInEx/config/BepInEx.cfg", "old settings");
    o = install_package(g, p1, log);
    rep.check(o.ok() && files_match(g, v1) && slurp(join(g, "BepInEx/config/BepInEx.cfg")) == "old settings", "only old settings there: the loader is installed around them");

    title("Refused, with nothing changed");
    auto refused = [&](const wchar_t *name, const Entries &there, const wchar_t *says, const std::string &what) {
        std::wstring f = make_game(base, name);
        put_all(f, there);
        std::string was = tree(f);
        Outcome x = install_package(f, p1, log);
        rep.check(x.err == Err::Loader && tree(f) == was && has_text(x.message, says), what + ": \"" + narrow(x.message) + "\"");
    };
    {
        Entries half = loader(L"5.4.21.0", "old");
        half.erase(half.begin());
        refused(L"half-other", half, L"winhttp.dll", "a different BepInEx 5 with a needed file missing");
        refused(L"bepinex4", loader(L"4.1.0.0", "4"), L"BepInEx 4.1.0.0", "BepInEx 4");
        refused(L"bepinex53", loader(L"5.3.0.0", "53"), L"BepInEx 5.3.0.0", "BepInEx 5.3");
        refused(L"bepinex6", { { "winhttp.dll", "x" }, { "BepInEx/core/BepInEx.Core.dll", "6" } }, L"BepInEx 6", "BepInEx 6");
        refused(L"melon", { { "MelonLoader/net35/MelonLoader.dll", "m" }, { "version.dll", "m" } }, L"MelonLoader", "MelonLoader");
        refused(L"foreign-proxy", { { "winhttp.dll", "somebody else's" } }, L"winhttp.dll", "a winhttp.dll from something else");
    }

    title("Copies put in by hand");
    g = make_game(base, L"manual");
    put_all(g, v1);
    user_data(g);
    {
        State st = read_state(g);
        rep.check(st.kind == Kind::Manual && st.version == "1.0.0", "read as put in by hand, version 1.0.0");
    }
    o = install_package(g, pkg_of(make_zip(with(load1, mod2)), "1.1.0"), log);
    rep.check(o.ok() && files_match(g, mod2) && !is_file(join(g, MOD + "old-notes.txt")) && settings_kept(g) && record_read(g, rec, &problem) && !rec.loader, "updates, dropping the old file, and leaves the loader alone");
    g = make_game(base, L"manual-remove");
    put_all(g, v1);
    o = uninstall_mod(g, false, log);
    rep.check(o.ok() && !is_dir(join(g, MOD_DIR)) && files_match(g, load1), "uninstall removes Jisei and leaves the loader: " + narrow(o.message));
    g = make_game(base, L"damaged-record");
    install_package(g, p1, log);
    put(g, RECORD_REL, "{ this is not json");
    {
        State st = read_state(g);
        rep.check(st.kind == Kind::Manual && !st.record_problem.empty() && st.version == "1.0.0", "a damaged record: treated as put in by hand, version read from Jisei.dll");
    }
    put(g, RECORD_REL, "{\"schema\":1,\"version\":\"1.0.0\",\"loader\":true,\"files\":[{\"path\":\"ShogunShowdown.exe\",\"sha256\":\"00\"}]}");
    o = uninstall_mod(g, false, log);
    rep.check(o.ok() && game_untouched(g), "a record naming a game file is not believed, and the game file stays");

    title("A failure part way undoes everything");
    g = make_game(base, L"rollback");
    put(g, DLL, fake_jisei(L"0.9.5.0", "by hand"));
    make_dirs(join(g, MOD + "LICENSE"));   // a folder where the release has a file: writing it fails
    user_data(g);
    before = tree(g);
    o = install_package(g, p2, log);
    rep.check(o.err == Err::WriteFailed && has_text(o.message, L"Nothing was changed"), "the install fails and says nothing was changed: \"" + narrow(o.message) + "\"");
    rep.check(tree(g) == before, "every file is back as it was; no loader, copies or new folders are left");

    title("Uninstall with a file in use, then again");
    g = make_game(base, L"in-use");
    install_package(g, p1, log);
    {
        HANDLE h = CreateFileW(join(g, "winhttp.dll").c_str(), GENERIC_READ, FILE_SHARE_READ, nullptr, OPEN_EXISTING, 0, nullptr);
        o = uninstall_mod(g, false, log);
        rep.check(!o.ok() && has_text(o.message, L"winhttp.dll") && read_state(g).record.loader, "says so, and keeps the record: \"" + narrow(o.message) + "\"");
        CloseHandle(h);
        o = uninstall_mod(g, false, log);
        rep.check(o.ok() && tree(g) == clean, "the second try finishes the job");
    }

    title("Long paths (past Windows' 260-character limit)");
    g = make_game(base, L"long-" + std::wstring(120, L'x'));
    {
        const std::string deep = MOD + "licenses/prism/concurrentqueue/LICENSE.md";
        Entries d1 = v1, d2 = v2;
        d1.push_back({ deep, "deep licence" });
        d2.push_back({ deep, "deep licence, changed" });
        o = install_package(g, pkg_of(make_zip(d1), "1.0.0"), log);
        rep.check(o.ok() && files_match(g, d1), "installs: " + narrow(o.message));
        o = install_package(g, pkg_of(make_zip(d2), "1.1.0"), log);
        rep.check(o.ok() && files_match(g, d2) && !is_dir(join(g, BACKUPS_REL)), "updates: " + narrow(o.message));
        o = uninstall_mod(g, true, log);
        rep.check(o.ok() && tree(g) == clean, "uninstalls: " + narrow(o.message));
    }

    title("Windows refusing writes to the game folder (the window then offers to restart as administrator)");
    g = make_game(base, L"denied");
    install_package(g, p1, log);
    if (rep.check(deny_writes(g, true), "writes in the fake game folder are denied to this user")) {
        before = tree(g);
        o = check_writable(g);
        rep.check(o.err == Err::AccessDenied, "the check before an install says so: \"" + narrow(o.message) + "\"");
        o = install_package(g, p2, log);
        rep.check(o.err == Err::AccessDenied, "an install that tries anyway is refused: \"" + narrow(o.message) + "\"");
        o = uninstall_mod(g, false, log);
        rep.check(o.err == Err::AccessDenied, "an uninstall that tries anyway is refused too: \"" + narrow(o.message) + "\"");
        rep.check(deny_writes(g, false), "writes are allowed again");
        rep.check(tree(g) == before, "nothing in the folder changed");
        rep.check(check_writable(g).ok() && install_package(g, p2, log).ok(), "with writes allowed again, the update goes ahead");
    }

    title("Zip entries that would land outside the game folder, or aren't Jisei's");
    {
        const char *bad[] = { "../evil.dll", "..\\evil.dll", "BepInEx/../../evil.dll", "C:/evil.dll", "/evil.dll", "\\evil.dll",
                              "winhttp.dll:evil", "BepInEx/CON", "evil.dll." };
        int n = 0;
        for (auto b : bad) {
            g = make_game(base, L"slip-" + std::to_wstring(++n));
            std::wstring around = parent_of(g);
            before = tree(around);
            std::string z = make_bad_zip(v1, b);
            if (!rep.check(!z.empty(), std::string("a zip holding \"") + b + "\" was built")) continue;
            o = install_package(g, pkg_of(z, "1.0.0"), log);
            rep.check(o.err == Err::UnsafeZip && tree(around) == before, std::string("\"") + b + "\" is refused before anything is written: \"" + narrow(o.message) + "\"");
        }
        rep.check(!is_file(L"C:\\evil.dll") && !is_file(join_w(base, L"evil.dll")), "no evil.dll anywhere it could have landed");
        g = make_game(base, L"strays");
        user_data(g);
        o = install_package(g, pkg_of(make_zip(with(v1, { { "ShogunShowdown.exe", "evil" }, { "BepInEx/plugins/Other.dll", "evil" }, { SETTINGS_REL, "evil" }, { RECORD_REL, "{}" } })), "1.0.0"), log);
        rep.check(o.ok() && game_untouched(g) && settings_kept(g) && !is_file(join(g, "BepInEx/plugins/Other.dll")) && record_read(g, rec, &problem),
                  "a game file, another mod's file, the settings and the record in a zip are all skipped");
    }

    title("Downloads that are wrong");
    g = make_game(base, L"hash");
    {
        Package bad = p1;
        bad.expected_sha256 = std::string(64, '0');
        o = install_package(g, bad, log);
        rep.check(o.err == Err::HashMismatch && tree(g) == clean, "a checksum that doesn't match: \"" + narrow(o.message) + "\"");
        std::string damaged = z1;
        // inside the first entry's compressed data, after its 30-byte header, name and extra field
        size_t data_at = 30 + (unsigned char)damaged[26] + ((unsigned char)damaged[27] << 8) + (unsigned char)damaged[28] + ((unsigned char)damaged[29] << 8);
        damaged[data_at + 5] ^= 0x5A;
        o = install_package(g, pkg_of(damaged, "1.0.0"), log);
        rep.check(!o.ok() && tree(g) == clean, "a damaged zip: \"" + narrow(o.message) + "\"");
        o = install_package(g, pkg_of(make_zip(load1), "1.0.0"), log);
        rep.check(o.err == Err::NotJisei && tree(g) == clean, "a zip without Jisei: \"" + narrow(o.message) + "\"");
        o = install_package(g, pkg_of(make_zip(mod1), "1.0.0"), log);
        rep.check(o.err == Err::Loader && tree(g) == clean, "a zip without the loader: \"" + narrow(o.message) + "\"");
        o = install_package(join_w(base, L"not-a-game"), p1, log);
        rep.check(o.err == Err::NotGameFolder, "a folder without the game: \"" + narrow(o.message) + "\"");
        o = uninstall_mod(g, false, log);
        rep.check(o.err == Err::NotInstalled, "uninstall with nothing installed: \"" + narrow(o.message) + "\"");
    }

    title("The game running");
    g = make_game(base, L"running");
    install_package(g, p1, log);
    before = tree(g);
    game_running = always_running;
    o = install_package(g, p2, log);
    rep.check(o.err == Err::GameRunning && tree(g) == before, "install is refused: \"" + narrow(o.message) + "\"");
    o = uninstall_mod(g, true, log);
    rep.check(o.err == Err::GameRunning && tree(g) == before, "uninstall is refused: \"" + narrow(o.message) + "\"");
    game_running = never_running;

    if (!real_zip.empty()) {
        title("The real release zip, offline");
        Package real;
        std::wstring why;
        if (rep.check(package_from_file(real_zip, real, &why), "it is readable: " + narrow(why))) {
            g = make_game(base, L"real-zip");
            o = install_package(g, real, log);
            State st = read_state(g);
            rep.check(o.ok() && st.kind == Kind::Managed && st.version == real.version && st.dll_version == real.version && st.changed.empty() && st.missing.empty() &&
                      !st.loader_version.empty(), "installs and reads back as " + st.version + " with BepInEx " + st.loader_version + " " + narrow(o.message));
            rep.line("        " + std::to_string(st.record.files.size()) + " files:");
            for (auto &f : st.record.files) rep.line("        " + f.path);
            o = uninstall_mod(g, false, log);
            rep.check(o.ok() && tree(g) == clean, "uninstall leaves the folder exactly as before");
        }
    }
    return rep.finish();
}

int run_livetest(const std::wstring &dir_in)
{
    if (inside_real_game(normalize_dir(dir_in))) return refuse(normalize_dir(dir_in), L"live test");
    std::wstring base = join_w(normalize_dir(dir_in), L"livetest");
    make_dirs(base);
    rep.open(join_w(normalize_dir(dir_in), L"livetest-report.txt"));
    rep.line("Jisei Installer " INSTALLER_VERSION " live test, in " + narrow(base));
    LogFn log = logger();

    std::vector<std::wstring> checked;
    std::wstring found = detect_game(&checked);
    rep.line("Steam detection (read only, nothing is written there): " + (found.empty() ? std::string("not found") : narrow(found)));
    for (auto &c : checked) rep.line("    looked in " + narrow(c));
    rep.line(std::string("The real game running right now: ") + (real_game_running() ? "yes (installs below will be refused)" : "no"));

    rep.line("");
    rep.line("The release list from GitHub");
    ReleaseList list = fetch_releases();
    if (!rep.check(list.result.ok(), "GitHub answered: " + narrow(list.result.message))) return rep.finish();
    const Release *latest = latest_of(list.releases);
    if (!rep.check(latest != nullptr, "a latest release with a zip exists")) return rep.finish();
    rep.line("    latest: " + latest->tag + ", " + latest->asset_name + ", " + std::to_string(latest->asset_size) + " bytes, sha256 " + latest->asset_sha256);
    const Release *previous = nullptr;
    for (auto &r : list.releases)
        if (!r.draft && !r.prerelease && !r.asset_url.empty() && compare_versions(r.version, latest->version) < 0 &&
            (!previous || compare_versions(r.version, previous->version) > 0)) previous = &r;
    rep.check(!latest->asset_sha256.empty(), "GitHub lists a SHA-256 digest for it");

    rep.line("");
    rep.line("Download and install the latest release into a fake game folder");
    Package pkg;
    Outcome o = download_release(*latest, pkg.data);
    if (!rep.check(o.ok(), "downloaded " + std::to_string(pkg.data.size()) + " bytes: " + narrow(o.message))) return rep.finish();
    rep.check(sha256_hex(pkg.data) == latest->asset_sha256, "its SHA-256 matches the digest GitHub lists");
    pkg.version = latest->version;
    pkg.name = latest->asset_name;
    pkg.source = latest->asset_url;
    pkg.expected_sha256 = latest->asset_sha256;
    pkg.from_github = true;
    std::wstring g = make_game(base, L"fresh");
    std::string clean = tree(g);
    o = install_package(g, pkg, log);
    rep.check(o.ok(), "installed: " + narrow(o.message));
    State st = read_state(g);
    rep.check(st.kind == Kind::Managed && st.version == latest->version && st.dll_version == latest->version,
              "reads back as " + st.version + "; the installed Jisei.dll says " + st.dll_version);
    Record rec;
    std::wstring problem;
    if (record_read(g, rec, &problem)) {
        bool same = true;
        for (auto &f : rec.files) if (sha256_hex(slurp(join(g, f.path))) != f.sha256) same = false;
        rep.check(same && rec.asset_sha256 == latest->asset_sha256, "the record lists " + std::to_string(rec.files.size()) + " files, each matching its hash");
        for (auto &f : rec.files) rep.line("    " + f.path);
    }
    rep.check(is_file(join(g, DLL_REL)) && is_file(join(g, "winhttp.dll")), "Jisei and the loader are in place");
    o = uninstall_mod(g, false, log);
    rep.check(o.ok() && tree(g) == clean, "uninstall leaves the fake game folder exactly as before");

    if (previous) {
        rep.line("");
        rep.line("Update from " + previous->version + ", put in by hand, to " + latest->version);
        std::string old;
        o = download_release(*previous, old);
        if (rep.check(o.ok() && sha256_hex(old) == previous->asset_sha256, "downloaded " + previous->asset_name + "; its SHA-256 matches GitHub's digest")) {
            g = make_game(base, L"manual-update");
            mz_zip_archive z;
            memset(&z, 0, sizeof z);
            if (mz_zip_reader_init_mem(&z, old.data(), old.size(), 0)) {
                for (mz_uint i = 0; i < mz_zip_reader_get_num_files(&z); i++) {
                    mz_zip_archive_file_stat s;
                    if (!mz_zip_reader_file_stat(&z, i, &s) || s.m_is_directory) continue;
                    size_t n = 0;
                    void *p = mz_zip_reader_extract_to_heap(&z, i, &n, 0);
                    if (p) { put(g, s.m_filename, std::string((const char *)p, n)); mz_free(p); }
                }
                mz_zip_reader_end(&z);
            }
            user_data(g);
            st = read_state(g);
            rep.check(st.kind == Kind::Manual && st.version == previous->version, "the copy put in by hand reads as " + previous->version + ", from Jisei.dll");
            o = install_package(g, pkg, log);
            rep.check(o.ok(), "updated: " + narrow(o.message));
            st = read_state(g);
            rep.check(st.kind == Kind::Managed && st.version == latest->version && st.dll_version == latest->version, "now " + st.version);
            rep.check(settings_kept(g), "the settings are the same");
            rep.check(!is_dir(join(g, BACKUPS_REL)), "no copies are left behind");
            o = uninstall_mod(g, false, log);
            rep.check(o.ok() && !is_dir(join(g, MOD_DIR)) && settings_kept(g),
                      "uninstall removes the mod and keeps the settings");
        }
    }
    return rep.finish();
}
