// Install, update and uninstall, with the install record and backups.
//
// What is Jisei's: everything in BepInEx\plugins\Jisei. The settings, BepInEx\config\jisei.cfg, are never written by
// an install and are removed only when the player says so on uninstall.
//
// BepInEx, the loader, may be shared with other mods, so it is handled apart (plan_loader):
//   none there        the release's copy is installed, and the record says so
//   BepInEx 5 there   it is left alone; files missing from the very same version are filled in
//   anything else     nothing is installed, and the player is told why
// Uninstall removes the loader only if this installer added it, it is unchanged, and no other mod is there.
//
// Every file an install replaces or removes is copied aside first, into Jisei\backups\<time>. If any step fails,
// everything goes back as it was. The copies are removed at the end either way.
#include "app.h"
#include "../third_party/miniz/miniz.h"
#include <algorithm>
#include <cstdio>
#include <cstring>
#include <set>

// ---------------------------------------------------------------- names

bool is_user_data_name(const std::string &rel) { return lower_a(rel) == lower_a(SETTINGS_REL); }

std::vector<std::wstring> user_data_files(const std::wstring &game)
{
    std::vector<std::wstring> out;
    if (is_file(join(game, SETTINGS_REL))) out.push_back(join(game, SETTINGS_REL));
    return out;
}

static bool below(const std::string &rel, const char *dir)
{
    std::string d = lower_a(dir) + "/";
    return lower_a(rel).compare(0, d.size(), d) == 0;
}

static bool is_config_ini(const std::string &rel) { return lower_a(rel) == "doorstop_config.ini"; }   // players may edit it

static bool is_loader_file(const std::string &rel)
{
    std::string l = lower_a(rel);
    return l == "winhttp.dll" || l == ".doorstop_version" || is_config_ini(rel) || below(rel, "BepInEx/core");
}

static bool reserved_device(const std::string &part)
{
    std::string base = lower_a(part.substr(0, part.find('.')));
    static const char *names[] = { "con", "prn", "aux", "nul", "conin$", "conout$" };
    for (auto n : names) if (base == n) return true;
    if (base.size() == 4 && (base.compare(0, 3, "com") == 0 || base.compare(0, 3, "lpt") == 0) && base[3] >= '0' && base[3] <= '9') return true;
    return false;
}

// A zip entry name made safe to place below the game folder, or false. Rejects absolute paths, drive letters,
// streams, "..", empty parts, device names, and names Windows would quietly change (trailing dots or spaces).
bool safe_rel_path(const std::string &raw, std::string &out)
{
    out.clear();
    if (raw.empty() || raw.size() > 400) return false;
    std::string n = raw;
    for (auto &c : n) if (c == '\\') c = '/';
    if (n[0] == '/') return false;
    if (n.find(':') != std::string::npos) return false;
    bool dir = n.back() == '/';
    if (dir) n.pop_back();
    if (n.empty()) return false;
    size_t i = 0;
    while (true) {
        size_t j = n.find('/', i);
        std::string part = n.substr(i, j == std::string::npos ? std::string::npos : j - i);
        if (part.empty() || part == "." || part == "..") return false;
        if (part.back() == '.' || part.back() == ' ') return false;
        for (unsigned char c : part) if (c < 0x20 || c == '<' || c == '>' || c == '"' || c == '|' || c == '?' || c == '*') return false;
        if (reserved_device(part)) return false;
        if (!out.empty()) out += '/';
        out += part;
        if (j == std::string::npos) break;
        i = j + 1;
    }
    if (dir) out += '/';
    return true;
}

static bool inside(const std::wstring &game, const std::wstring &path)
{
    std::wstring full = normalize_dir(path);
    return full.size() > game.size() + 1 && same_path(full.substr(0, game.size()), game) && full[game.size()] == L'\\';
}

static bool reserved_in_zip(const std::string &rel)
{
    std::string l = lower_a(rel);
    return l == lower_a(RECORD_REL) || l.compare(0, strlen(BACKUPS_REL) + 1, lower_a(BACKUPS_REL) + "/") == 0 || l == lower_a(BACKUPS_REL);
}

// ---------------------------------------------------------------- the zip

struct ZipEntry { std::string rel; std::string data; };

static Outcome read_zip(const std::string &zipdata, std::vector<ZipEntry> &files)
{
    Outcome o;
    files.clear();
    mz_zip_archive z;
    memset(&z, 0, sizeof z);
    if (!mz_zip_reader_init_mem(&z, zipdata.data(), zipdata.size(), 0)) {
        o.err = Err::BadZip;
        o.message = L"The release file is not a zip file that can be read, so nothing was installed.";
        return o;
    }
    mz_uint count = mz_zip_reader_get_num_files(&z);
    std::vector<std::pair<mz_uint, std::string>> plan;
    std::set<std::string> seen;
    unsigned long long total = 0;
    // every name is checked before anything is unpacked or written
    for (mz_uint i = 0; i < count && o.ok(); i++) {
        mz_uint need = mz_zip_reader_get_filename(&z, i, nullptr, 0);
        mz_zip_archive_file_stat st;
        if (need == 0 || need >= MZ_ZIP_MAX_ARCHIVE_FILENAME_SIZE || !mz_zip_reader_file_stat(&z, i, &st)) {
            o.err = Err::UnsafeZip;
            o.message = L"The release file holds an entry with a name that can't be read, so nothing was installed.";
            break;
        }
        std::string name = st.m_filename, rel;
        if (!safe_rel_path(name, rel)) {
            o.err = Err::UnsafeZip;
            o.message = L"The release file holds an entry that would land outside the game folder (" + widen(name) + L"), so nothing was installed.";
            break;
        }
        unsigned made_by = (st.m_version_made_by >> 8) & 0xFF;
        unsigned mode = (st.m_external_attr >> 16) & 0170000;
        if (made_by == 3 && mode == 0120000) {
            o.err = Err::UnsafeZip;
            o.message = L"The release file holds a link (" + widen(name) + L"), which this installer does not place, so nothing was installed.";
            break;
        }
        if (st.m_is_directory || rel.back() == '/') continue;
        if (st.m_is_encrypted || !st.m_is_supported) {
            o.err = Err::BadZip;
            o.message = L"The release file uses a kind of zip compression this installer can't unpack, so nothing was installed.";
            break;
        }
        if (!seen.insert(lower_a(rel)).second) {
            o.err = Err::BadZip;
            o.message = L"The release file holds " + widen(rel) + L" twice, so nothing was installed.";
            break;
        }
        total += st.m_uncomp_size;
        if (total > (256ULL << 20)) {
            o.err = Err::BadZip;
            o.message = L"The release file unpacks to far more than a Jisei release should, so nothing was installed.";
            break;
        }
        plan.emplace_back(i, rel);
    }
    for (size_t k = 0; k < plan.size() && o.ok(); k++) {
        size_t size = 0;
        void *p = mz_zip_reader_extract_to_heap(&z, plan[k].first, &size, 0);
        if (!p) {
            o.err = Err::BadZip;
            o.message = L"The release file is damaged (" + widen(plan[k].second) + L" could not be unpacked), so nothing was installed.";
            break;
        }
        files.push_back({ plan[k].second, std::string((const char *)p, size) });
        mz_free(p);
    }
    mz_zip_reader_end(&z);
    if (!o.ok()) files.clear();
    return o;
}

std::string zip_dll_version(const std::string &zipdata)
{
    mz_zip_archive z;
    memset(&z, 0, sizeof z);
    if (!mz_zip_reader_init_mem(&z, zipdata.data(), zipdata.size(), 0)) return std::string();
    std::string v;
    int i = mz_zip_reader_locate_file(&z, DLL_REL, nullptr, 0);
    if (i >= 0) {
        size_t size = 0;
        void *p = mz_zip_reader_extract_to_heap(&z, (mz_uint)i, &size, 0);
        if (p) { v = dll_version(std::string((const char *)p, size)); mz_free(p); }
    }
    mz_zip_reader_end(&z);
    return v;
}

bool package_from_file(const std::wstring &zip, Package &pkg, std::wstring *problem)
{
    pkg = Package();
    DWORD e = 0;
    if (!read_whole(zip, pkg.data, &e)) {
        if (problem) *problem = L"Could not read " + zip + L": " + sys_error_text(e) + L".";
        return false;
    }
    pkg.name = narrow(file_name_of(zip));
    pkg.source = "file " + narrow(zip);
    pkg.version = zip_dll_version(pkg.data);
    if (pkg.version.empty()) {
        // fall back on the file name, Jisei-X.Y.Z.zip
        std::string n = lower_a(pkg.name);
        if (n.compare(0, 6, "jisei-") == 0 && n.size() > 10 && n.compare(n.size() - 4, 4, ".zip") == 0) {
            std::string v = pkg.name.substr(6, pkg.name.size() - 10);
            int parts[3];
            if (parse_version(v, parts)) pkg.version = v;
        }
    }
    if (pkg.version.empty()) {
        if (problem) *problem = L"Could not tell which Jisei version " + file_name_of(zip) + L" holds.";
        return false;
    }
    return true;
}

// ---------------------------------------------------------------- the install record

std::string record_json(const Record &r)
{
    std::string s = "{\n";
    s += "  \"schema\": " + std::to_string(r.schema) + ",\n";
    s += "  \"mod\": \"Jisei\",\n";
    s += "  \"version\": " + json_quote(r.version) + ",\n";
    s += "  \"installed_at\": " + json_quote(r.installed_at) + ",\n";
    s += "  \"installer\": " + json_quote(r.installer) + ",\n";
    s += "  \"source\": " + json_quote(r.source) + ",\n";
    s += "  \"asset\": " + json_quote(r.asset) + ",\n";
    s += "  \"asset_sha256\": " + json_quote(r.asset_sha256) + ",\n";
    s += std::string("  \"loader\": ") + (r.loader ? "true" : "false") + ",\n";
    s += "  \"files\": [";
    for (size_t i = 0; i < r.files.size(); i++)
        s += std::string(i ? ",\n" : "\n") + "    {\"path\": " + json_quote(r.files[i].path) + ", \"sha256\": " + json_quote(r.files[i].sha256) + "}";
    s += r.files.empty() ? "]\n" : "\n  ]\n";
    s += "}\n";
    return s;
}

bool record_read(const std::wstring &game, Record &r, std::wstring *problem)
{
    r = Record();
    if (problem) problem->clear();
    std::wstring path = join(game, RECORD_REL);
    if (!is_file(path)) return false;
    std::string text, err;
    Json j;
    auto damaged = [&](const std::wstring &why) { if (problem) *problem = why; return false; };
    if (!read_whole(path, text)) return damaged(L"it can't be opened");
    if (!json_parse(text, j, &err) || j.type != Json::Obj) return damaged(L"it is not valid JSON");
    if (j.num("schema") != 1) return damaged(L"it was written by a newer installer");
    r.version = j.str("version");
    int v[3];
    if (!parse_version(r.version, v)) return damaged(L"it has no version");
    r.installed_at = j.str("installed_at");
    r.installer = j.str("installer");
    r.source = j.str("source");
    r.asset = j.str("asset");
    r.asset_sha256 = j.str("asset_sha256");
    r.loader = j.flag("loader");
    const Json *files = j.get("files");
    if (!files || files->type != Json::Arr || files->a.empty()) return damaged(L"it lists no files");
    for (auto &f : files->a) {
        std::string rel;
        if (f.type != Json::Obj || !safe_rel_path(f.str("path"), rel) || rel.back() == '/' || reserved_in_zip(rel) ||
            !(below(rel, MOD_DIR) || is_loader_file(rel)))
            return damaged(L"it lists a file that is neither Jisei's nor the loader's");
        r.files.push_back({ rel, lower_a(f.str("sha256")) });
    }
    return true;
}

// ---------------------------------------------------------------- state

State read_state(const std::wstring &game_in)
{
    State st;
    st.game = normalize_dir(game_in);
    st.game_ok = is_game_folder(st.game);
    if (!st.game_ok) return st;
    std::string dll, loader;
    bool has_dll = read_whole(join(st.game, DLL_REL), dll);
    if (has_dll) st.dll_version = dll_version(dll);
    if (read_whole(join(st.game, LOADER_DLL_REL), loader)) st.loader_version = version_field(loader, L"FileVersion");
    st.user_data = user_data_files(st.game);
    if (record_read(st.game, st.record, &st.record_problem)) {
        st.kind = Kind::Managed;
        st.version = st.record.version;
        for (auto &f : st.record.files) {
            std::string data;
            std::wstring p = join(st.game, f.path);
            if (!is_file(p)) st.missing.push_back(f.path);
            else if (!is_config_ini(f.path) && read_whole(p, data) && sha256_hex(data) != f.sha256) st.changed.push_back(f.path);
        }
        // Jisei.dll replaced by hand since: believe the file, not the record
        for (auto &c : st.changed) if (lower_a(c) == lower_a(DLL_REL) && dll_is_jisei(dll)) st.version = st.dll_version;
    } else if (is_dir(join(st.game, MOD_DIR))) {
        st.kind = Kind::Manual;
        st.version = st.dll_version;
    }
    return st;
}

// ---------------------------------------------------------------- the loader

static std::string file_version(const std::wstring &path)
{
    std::string bytes;
    return read_whole(path, bytes) ? version_field(bytes, L"FileVersion") : std::string();
}

static bool loader_changed(const State &st)
{
    for (auto &c : st.changed) if (is_loader_file(c)) return true;
    return false;
}

// Which of the release's loader files to write, and whether the loader is this installer's to keep and remove.
struct LoaderPlan { std::set<std::string> write; bool ours = false; };

static Outcome plan_loader(const std::wstring &game, const State &st, const std::vector<ZipEntry> &bundle, LoaderPlan &plan, LogFn log)
{
    Outcome o;
    auto stop = [&](const std::wstring &why) {
        o.err = Err::Loader;
        o.message = why + L"\n\nNothing was installed.";
        return o;
    };
    auto all = [&]() { for (auto &f : bundle) plan.write.insert(lower_a(f.rel)); plan.ours = true; };
    auto names = [](const std::vector<std::string> &v) {
        std::wstring s;
        for (auto &n : v) s += L"\n" + native(n);
        return s;
    };

    std::string ours;
    for (auto &f : bundle) if (lower_a(f.rel) == lower_a(LOADER_DLL_REL)) ours = version_field(f.data, L"FileVersion");
    if (ours.empty()) return stop(L"This release doesn't hold the BepInEx loader Jisei needs, so it can't be installed.");

    if (is_dir(join_w(game, L"MelonLoader")))
        return stop(L"This game folder has MelonLoader in it. Jisei needs BepInEx 5, and the two can't be used together.");
    if (is_file(join(game, "BepInEx/core/BepInEx.Core.dll")))
        return stop(L"This game folder has BepInEx 6 in it. Jisei needs BepInEx 5, and replacing it could break your other mods.");

    std::vector<std::string> missing, different;
    for (auto &f : bundle) {
        std::string there;
        if (!is_file(join(game, f.rel))) missing.push_back(f.rel);
        else if (!read_whole(join(game, f.rel), there) || there != f.data) different.push_back(f.rel);
    }

    // The one this installer added, and nobody has changed: it follows the release.
    if (st.kind == Kind::Managed && st.record.loader && !loader_changed(st)) {
        all();
        for (auto &f : st.record.files)
            if (is_config_ini(f.path) && is_file(join(game, f.path))) {
                std::string now;
                read_whole(join(game, f.path), now);
                if (sha256_hex(now) != f.sha256) { plan.write.erase(lower_a(f.path)); log(L"Left doorstop_config.ini as you changed it."); }
            }
        return o;
    }

    std::string there = file_version(join(game, LOADER_DLL_REL));
    if (!is_file(join(game, LOADER_DLL_REL))) {
        if (!different.empty())
            return stop(L"This game folder holds files of another mod loader, or part of one:" + names(different) +
                        L"\n\nIf you no longer use it, remove them and try again.");
        all();
        log(L"BepInEx isn't there, so BepInEx " + widen(ours) + L" is installed too.");
        return o;
    }
    int major = 0, minor = 0;
    if (sscanf(there.c_str(), "%d.%d", &major, &minor) != 2 || major != 5 || minor < 4)
        return stop(L"This game folder has " + (there.empty() ? std::wstring(L"a BepInEx whose version can't be read") : L"BepInEx " + widen(there)) +
                    L" in it. Jisei needs BepInEx 5.4 or a later version 5. Update BepInEx, then try again.");
    if (there == ours) {
        for (auto &m : missing) plan.write.insert(lower_a(m));
        if (missing.empty()) log(L"BepInEx " + widen(there) + L" is already there, so it is left as it is.");
        else log(L"BepInEx " + widen(there) + L" is already there; its missing files are filled in, and the rest is left as it is.");
        return o;
    }
    std::vector<std::string> needed;
    for (auto &m : missing)
        for (auto n : { "winhttp.dll", "doorstop_config.ini", "bepinex/core/bepinex.preloader.dll", "bepinex/core/0harmony.dll", "bepinex/core/mono.cecil.dll",
                        "bepinex/core/monomod.runtimedetour.dll", "bepinex/core/monomod.utils.dll" })
            if (lower_a(m) == n) needed.push_back(m);
    if (!needed.empty())
        return stop(L"This game folder has BepInEx " + widen(there) + L" in it, but these files are missing:" + names(needed) +
                    L"\n\nInstall BepInEx again, then try again.");
    log(L"BepInEx " + widen(there) + L" is already there, so it is left as it is.");
    return o;
}

// Plugins and patchers that aren't Jisei's.
static bool other_mods(const std::wstring &game)
{
    if (!list_files_rel(game, "BepInEx/patchers").empty()) return true;
    for (auto &p : list_files_rel(game, "BepInEx/plugins")) if (!below(p, MOD_DIR)) return true;
    return false;
}

// ---------------------------------------------------------------- writing

Outcome check_writable(const std::wstring &game)
{
    Outcome o;
    std::wstring probe = join_w(game, L"Jisei-installer-check.tmp");
    HANDLE h = CreateFileW(long_path(probe).c_str(), GENERIC_WRITE | DELETE, 0, nullptr, CREATE_ALWAYS,
                           FILE_ATTRIBUTE_TEMPORARY | FILE_FLAG_DELETE_ON_CLOSE, nullptr);
    if (h != INVALID_HANDLE_VALUE) { CloseHandle(h); return o; }
    DWORD e = GetLastError();
    if (e == ERROR_ACCESS_DENIED) {
        o.err = Err::AccessDenied;
        o.message = L"Windows did not allow this installer to write to the game folder:\n" + game;
    }
    return o;   // any other trouble shows up, in plain words, when the real files are written
}

static Outcome write_error(const std::string &rel, DWORD e, const wchar_t *what)
{
    Outcome o;
    std::wstring f = native(rel);
    if (e == ERROR_ACCESS_DENIED) {
        o.err = Err::AccessDenied;
        o.message = L"Windows did not allow this installer to " + std::wstring(what) + L" " + f + L" in the game folder.";
    } else if (e == ERROR_SHARING_VIOLATION || e == ERROR_LOCK_VIOLATION || e == ERROR_USER_MAPPED_FILE) {
        o.err = Err::InUse;
        o.message = f + L" is in use by another program. Close the game, and anything else that may be using it, then try again.";
    } else if (e == ERROR_DISK_FULL || e == ERROR_HANDLE_DISK_FULL) {
        o.err = Err::WriteFailed;
        o.message = L"The disk is full, so " + f + L" could not be written.";
    } else {
        o.err = Err::WriteFailed;
        o.message = L"Could not " + std::wstring(what) + L" " + f + L": " + sys_error_text(e) + L".";
    }
    return o;
}

namespace {

// Everything an install changes, in order, so it can all be put back.
struct Journal {
    std::wstring game;
    std::string bdir;                       // <mod folder>/backups/<time>
    struct Step { bool created; std::wstring target, backup; };
    std::vector<Step> steps;
    std::vector<std::wstring> made_dirs;

    bool save(const std::string &rel, std::string &backup_rel, DWORD &e)
    {
        backup_rel = bdir + "/" + rel;
        std::wstring b = join(game, backup_rel);
        if (!make_dirs(parent_of(b), &made_dirs, &e)) return false;
        if (!copy_over(join(game, rel), b, &e)) return false;
        steps.push_back({ false, join(game, rel), b });
        return true;
    }
    void created(const std::wstring &target) { steps.push_back({ true, target, std::wstring() }); }
    bool dirs(const std::wstring &dir, DWORD &e) { return make_dirs(dir, &made_dirs, &e); }

    // false when something could not be put back; the copies then stay where they are
    bool rollback(std::wstring &trouble)
    {
        bool all = true;
        for (auto it = steps.rbegin(); it != steps.rend(); ++it) {
            if (it->created) {
                if (!remove_file(it->target)) { all = false; trouble += L"\n" + it->target; }
            } else if (!copy_over(it->backup, it->target)) {
                all = false;
                trouble += L"\n" + it->target + L" (its copy is at " + it->backup + L")";
            }
        }
        if (all) remove_tree(join(game, bdir));
        for (auto it = made_dirs.rbegin(); it != made_dirs.rend(); ++it) RemoveDirectoryW(long_path(*it).c_str());
        remove_empty_parents(join(game, MOD_DIR), join(game, BACKUPS_REL));
        return all;
    }

    void commit()
    {
        for (auto &s : steps) if (!s.created) remove_file(s.backup);
        remove_empty_dirs(join(game, bdir));
        remove_empty_parents(join(game, MOD_DIR), join(game, BACKUPS_REL));
    }
};

} // namespace

Outcome install_package(const std::wstring &game_in, const Package &pkg, LogFn log)
{
    Outcome o;
    std::wstring game = normalize_dir(game_in);
    if (!is_game_folder(game)) {
        o.err = Err::NotGameFolder;
        o.message = L"This folder doesn't hold " GAME_EXE L", so it isn't the " GAME_TITLE L" folder:\n" + game;
        return o;
    }
    if (game_running()) {
        o.err = Err::GameRunning;
        o.message = game_running_message(L"Install");
        return o;
    }

    // 1. the checksum, before the zip is even opened
    std::string actual = sha256_hex(pkg.data);
    if (!pkg.expected_sha256.empty()) {
        if (lower_a(pkg.expected_sha256) != actual) {
            o.err = Err::HashMismatch;
            o.message = L"The downloaded file does not match the checksum GitHub lists for it, so nothing was installed. "
                        L"It may have been damaged on the way. Try again; if it happens again, please tell the author.";
            log(L"Checksum expected " + widen(pkg.expected_sha256) + L", got " + widen(actual) + L".");
            return o;
        }
        log(L"The download matches the checksum GitHub lists for it.");
    } else if (pkg.from_github) {
        log(L"GitHub lists no checksum for this file, so it could not be compared. It came from GitHub over a secure connection.");
    } else {
        log(L"Installing from a file on this computer, so there is no GitHub checksum to compare.");
    }

    // 2. the zip: every name checked, every file unpacked into memory, before anything is written
    std::vector<ZipEntry> all;
    o = read_zip(pkg.data, all);
    if (!o.ok()) return o;
    std::vector<ZipEntry> files;
    std::vector<ZipEntry> bundle;                      // the loader's files, also in the list above
    bool has_dll = false;
    for (auto &f : all) {
        if (!inside(game, join(game, f.rel))) {
            o.err = Err::UnsafeZip;
            o.message = L"The release file holds an entry that would land outside the game folder (" + widen(f.rel) + L"), so nothing was installed.";
            return o;
        }
        if (is_user_data_name(f.rel)) { log(L"Skipped " + widen(f.rel) + L" in the zip: your settings are never replaced."); continue; }
        if (reserved_in_zip(f.rel)) { log(L"Skipped " + widen(f.rel) + L" in the zip: that name belongs to the installer."); continue; }
        if (is_loader_file(f.rel)) { bundle.push_back(f); files.push_back(std::move(f)); continue; }
        if (!below(f.rel, MOD_DIR)) { log(L"Skipped " + widen(f.rel) + L" in the zip: it is neither Jisei's nor the loader's."); continue; }
        if (lower_a(f.rel) == lower_a(DLL_REL)) has_dll = dll_is_jisei(f.data);
        files.push_back(std::move(f));
    }
    if (!has_dll) {
        o.err = Err::NotJisei;
        o.message = L"This zip doesn't hold Jisei, so nothing was installed.";
        return o;
    }

    // 3. what is there now
    State st = read_state(game);
    LoaderPlan loader;
    o = plan_loader(game, st, bundle, loader, log);
    if (!o.ok()) return o;
    std::vector<std::string> modtree;
    for (auto &p : list_files_rel(game, MOD_DIR)) if (!reserved_in_zip(p)) modtree.push_back(p);

    std::set<std::string> incoming;
    for (auto &f : files) incoming.insert(lower_a(f.rel));
    std::vector<std::string> drops;
    std::set<std::string> dropset;
    auto drop = [&](const std::string &p) { if (!incoming.count(lower_a(p)) && dropset.insert(lower_a(p)).second) drops.push_back(p); };
    if (loader.ours && st.kind == Kind::Managed && st.record.loader) for (auto &f : st.record.files) drop(f.path);
    for (auto &p : modtree) drop(p);

    // 4. the changes, each one journalled first
    Journal j;
    j.game = game;
    std::string stamp = narrow(utc_stamp_now());
    j.bdir = std::string(BACKUPS_REL) + "/" + stamp;
    for (int n = 2; is_dir(join(game, j.bdir)); n++) j.bdir = std::string(BACKUPS_REL) + "/" + stamp + "-" + std::to_string(n);

    auto fail = [&](Outcome bad) {
        std::wstring trouble;
        if (j.rollback(trouble)) bad.message += L"\n\nNothing was changed: every file is as it was before.";
        else bad.message += L"\n\nSome files could not be put back as they were:" + trouble;
        log(L"Install stopped; changes undone.");
        return bad;
    };

    Record rec;
    int replaced = 0, added = 0, removed = 0;
    for (auto &f : files) {
        std::wstring target = join(game, f.rel);
        DWORD e = 0;
        bool ours = loader.ours || !is_loader_file(f.rel);
        if (is_loader_file(f.rel) && !loader.write.count(lower_a(f.rel))) {
            if (ours) rec.files.push_back({ f.rel, sha256_hex(f.data) });
            continue;
        }
        if (is_dir(target)) {
            Outcome bad;
            bad.err = Err::WriteFailed;
            bad.message = L"Could not place " + native(f.rel) + L": a folder of that name is in the way.";
            return fail(bad);
        }
        if (is_file(target)) {
            std::string backup;
            if (!j.save(f.rel, backup, e)) return fail(write_error(f.rel, e, L"back up"));
            replaced++;
        } else {
            if (!j.dirs(parent_of(target), e)) return fail(write_error(f.rel, e, L"make a folder for"));
            j.created(target);
            added++;
        }
        if (!write_whole(target, f.data, &e)) return fail(write_error(f.rel, e, L"write"));
        if (ours) rec.files.push_back({ f.rel, sha256_hex(f.data) });
    }
    for (auto &p : drops) {
        std::wstring target = join(game, p);
        if (!is_file(target)) continue;
        DWORD e = 0;
        std::string backup;
        if (!j.save(p, backup, e)) return fail(write_error(p, e, L"back up"));
        if (!remove_file(target, &e)) return fail(write_error(p, e, L"remove"));
        log(L"Removed " + native(p) + L", which this version no longer ships.");
        removed++;
    }

    // 5. the record, last
    rec.version = pkg.version;
    rec.installed_at = utc_iso_now();
    rec.installer = "JiseiInstaller " INSTALLER_VERSION;
    rec.source = pkg.source;
    rec.asset = pkg.name;
    rec.asset_sha256 = actual;
    rec.loader = loader.ours;
    {
        std::wstring rp = join(game, RECORD_REL);
        DWORD e = 0;
        std::string backup;
        if (is_file(rp)) { if (!j.save(RECORD_REL, backup, e)) return fail(write_error(RECORD_REL, e, L"back up")); }
        else { if (!j.dirs(parent_of(rp), e)) return fail(write_error(RECORD_REL, e, L"make a folder for")); j.created(rp); }
        if (!write_whole(rp, record_json(rec), &e)) return fail(write_error(RECORD_REL, e, L"write"));
    }

    // 6. done: drop the copies that are no longer needed
    j.commit();
    std::wstring summary = L"Placed " + std::to_wstring(added + replaced) + L" files (" + std::to_wstring(added) + L" new, " +
                           std::to_wstring(replaced) + L" replaced)";
    if (removed) summary += L", removed " + std::to_wstring(removed);
    summary += L".";
    log(summary);
    if (replaced) log(L"The replaced files were copied aside first, to put back if anything failed; those copies are removed now.");
    if (!st.user_data.empty()) log(L"Your settings were left as they are.");
    return o;
}

Outcome uninstall_mod(const std::wstring &game_in, bool remove_user_data, LogFn log)
{
    Outcome o;
    std::wstring game = normalize_dir(game_in);
    if (!is_game_folder(game)) {
        o.err = Err::NotGameFolder;
        o.message = L"This folder doesn't hold " GAME_EXE L", so it isn't the " GAME_TITLE L" folder:\n" + game;
        return o;
    }
    if (game_running()) {
        o.err = Err::GameRunning;
        o.message = game_running_message(L"Uninstall");
        return o;
    }
    State st = read_state(game);
    if (st.kind == Kind::None && !(remove_user_data && !st.user_data.empty())) {
        o.err = Err::NotInstalled;
        o.message = L"Jisei is not installed in this folder, so there is nothing to remove.";
        return o;
    }
    std::vector<std::wstring> failed;
    bool denied = false;
    auto failure = [&](DWORD e, const std::wstring &what) {
        if (e == ERROR_ACCESS_DENIED) denied = true;
        failed.push_back(what);
    };
    DWORD e = 0;
    std::wstring about_loader;
    if (st.kind != Kind::None && is_file(join(game, LOADER_DLL_REL))) {
        if (st.kind != Kind::Managed || !st.record.loader) about_loader = L"BepInEx was left in place, because this installer didn't add it.";
        else if (loader_changed(st)) about_loader = L"BepInEx was left in place, because it was changed after this installer added it.";
        else if (other_mods(game)) about_loader = L"BepInEx was left in place, because other mods are using it.";
    }
    // The loader goes first and the record last, so that a second try still knows what to remove.
    bool take_loader = st.kind == Kind::Managed && st.record.loader && about_loader.empty();
    if (take_loader) {
        for (auto &f : st.record.files) {
            std::wstring p = join(game, f.path);
            if (!is_loader_file(f.path) || !is_file(p)) continue;
            if (!remove_file(p, &e)) failure(e, native(f.path));
        }
        // what BepInEx itself wrote
        for (auto n : { "BepInEx/LogOutput.log", "BepInEx/config/BepInEx.cfg" })
            if (is_file(join(game, n)) && !remove_file(join(game, n), &e)) failure(e, native(n));
        if (is_dir(join(game, "BepInEx/cache")) && !remove_tree(join(game, "BepInEx/cache"), &e)) failure(e, L"BepInEx\\cache");
        if (failed.empty()) about_loader = L"BepInEx, which this installer had added, is removed too.";
    }
    std::wstring moddir = join(game, MOD_DIR);
    if (failed.empty() && is_dir(moddir) && !remove_tree(moddir, &e)) failure(e, L"the Jisei folder");
    int data_removed = 0;
    if (remove_user_data) {
        for (auto &p : user_data_files(game)) {
            if (remove_file(p, &e)) data_removed++;
            else failure(e, file_name_of(p));
        }
    }
    if (take_loader) remove_empty_dirs(join(game, "BepInEx"));
    if (!failed.empty()) {
        o.err = denied ? Err::AccessDenied : Err::Partial;
        o.message = denied ? L"Windows did not allow this installer to remove some files:" : L"Some files could not be removed:";
        for (auto &f : failed) o.message += L"\n" + f;
        if (!denied) o.message += L"\n\nClose the game, and anything else that may be using them, then choose Uninstall again.";
        return o;
    }
    if (st.kind != Kind::None) log(L"Removed the Jisei folder.");
    if (!about_loader.empty()) log(about_loader);
    if (data_removed) log(L"Removed your settings.");
    else if (!st.user_data.empty()) log(L"Kept your settings.");
    o.message = about_loader;
    return o;
}
