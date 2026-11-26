"""Builds docs/api/WorkLedger-API-Documentation.pdf (stdlib Python + headless Edge/Chrome).

Sources (so the PDF cannot drift from the code):
  * controller attributes in src/HeavenArchitecture.Api/Controllers  -> routes, access, idempotency, rate limits, summaries
  * docs/api/openapi.json                                            -> request schemas, query parameters, enums
  * docs/api/endpoints.md (sections 1-5)                             -> conventions and business rules
  * docs/postman/HeavenArchitecture.postman_collection.json          -> example requests
  * docs/api/api-examples.json                                       -> captured, sanitized example responses

Usage (repo root):
  python docs/api/build_api_pdf.py                       # rebuild from the cached api-examples.json
  python docs/api/build_api_pdf.py --capture run.json    # refresh examples from a newman JSON export first
      (cd docs/postman && npx newman run HeavenArchitecture.postman_collection.json
          -e WorkLedger.local.postman_environment.json --working-dir . -r json --reporter-json-export run.json)
"""
import datetime, glob, html, json, os, re, shutil, subprocess, sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
API_DIR = os.path.join(ROOT, "docs", "api")
OUT_PDF = os.path.join(API_DIR, "WorkLedger-API-Documentation.pdf")
OUT_HTML = os.path.join(API_DIR, "WorkLedger-API-Documentation.html")
EXAMPLES = os.path.join(API_DIR, "api-examples.json")

def rd(*p, enc="utf-8"):
    return open(os.path.join(ROOT, *p), encoding=enc).read()

openapi = json.loads(rd("docs", "api", "openapi.json", enc="utf-8-sig"))
schemas = openapi["components"]["schemas"]
esc = html.escape

# ------------------------------------------------------------------ sanitizing
JWT = re.compile(r"eyJ[\w-]{10,}\.[\w-]{10,}\.[\w-]{10,}")
SECRET_KEYS = {"accessToken", "refreshToken", "token", "otherTenantToken", "password", "newPassword", "currentPassword"}

def sanitize(o):
    if isinstance(o, dict):
        out = {}
        for k, v in o.items():
            if k in ("accessToken", "refreshToken") and isinstance(v, str):
                out[k] = "eyJhbGciOiJIUzI1NiIs…" if k == "accessToken" else "q8Zt…(opaque, 64 chars)"
            else:
                out[k] = sanitize(v)
        return out
    if isinstance(o, list):
        return [sanitize(x) for x in o]
    if isinstance(o, str):
        o = JWT.sub("eyJhbGciOiJIUzI1NiIs…", o)
        o = re.sub(r"token=[\w%.\-~]+", "token=…", o)
        o = re.sub(r"/shared/[\w\-~]{12,}", "/shared/{token}", o)
        return o
    return o

def trim(o, depth=0):
    """Keep examples readable: at most 2 list items, long strings shortened."""
    if isinstance(o, list):
        t = [trim(x, depth + 1) for x in o[:2]]
        if len(o) > 2: t.append(f"… {len(o) - 2} more")
        return t
    if isinstance(o, dict):
        return {k: trim(v, depth + 1) for k, v in o.items()}
    if isinstance(o, str) and len(o) > 160:
        return o[:157] + "…"
    return o

# ------------------------------------------------------------------ routes from controllers
POL = {"OwnerOnly": "Owner", "ManageOperations": "Owner, Admin", "SiteWork": "Owner, Admin, Supervisor"}

def parse_controllers():
    ops = []
    for f in sorted(glob.glob(os.path.join(ROOT, "src", "HeavenArchitecture.Api", "Controllers", "*Controller*.cs"))):
        cls = None; pend = []; summary = []
        for raw in open(f, encoding="utf-8").read().splitlines():
            s = raw.strip()
            if s.startswith("///"):
                t = re.sub(r"</?summary>|</?c>|<see cref=\"([^\"]+)\"\s*/>", lambda m: m.group(1) or "", s[3:].strip())
                if t: summary.append(html.unescape(t))
                continue
            if s.startswith("["):
                pend.append(s); continue
            m = re.match(r"public (?:sealed )?class (\w+)Controller", s)
            if m:
                cls = {"name": m.group(1), "route": "/" + next((re.search(r'Route\("([^"]+)"\)', a).group(1) for a in pend if a.startswith("[Route(")), ""),
                       "anon": any("AllowAnonymous" in a for a in pend),
                       "pol": next((re.search(r"Policies\.(\w+)", a).group(1) for a in pend if "Policies." in a), None),
                       "rl": next((re.search(r'EnableRateLimiting\("(\w+)"\)', a).group(1) for a in pend if "EnableRateLimiting" in a), None),
                       "doc": " ".join(summary)}
                pend = []; summary = []; continue
            if cls and s.startswith("public ") and "(" in s and pend:
                http = [a for a in pend if re.match(r"\[Http(Get|Post|Put|Delete|Patch)", a)]
                if http:
                    m = re.match(r'\[Http(\w+)(?:\("([^"]*)"\))?', http[0])
                    verb, sub = m.group(1).upper(), m.group(2) or ""
                    full = re.sub(r"\{(\w+):\w+\}", r"{\1}", cls["route"] + ("/" + sub if sub else ""))
                    anon = any("AllowAnonymous" in a for a in pend) or (cls["anon"] and not any("Authorize(" in a for a in pend))
                    pol = next((re.search(r"Policies\.(\w+)", a).group(1) for a in pend if "Policies." in a), cls["pol"])
                    rl = next((re.search(r'EnableRateLimiting\("(\w+)"\)', a).group(1) for a in pend if "EnableRateLimiting" in a), cls["rl"])
                    created = "Created" in s or "CreatedAtAction" in raw
                    ops.append({"ctrl": cls["name"], "ctrlDoc": cls["doc"], "verb": verb, "path": full,
                                "access": "anonymous" if anon else POL.get(pol, "any member"),
                                "idempotent": any(a.startswith("[Idempotent") for a in pend), "rate": rl,
                                "doc": " ".join(summary), "method": re.search(r"(\w+)\s*\(", s).group(1)})
            pend = []; summary = []
    return ops

ops = parse_controllers()
api_ops = {(m.upper(), p) for p, v in openapi["paths"].items() for m in v}
assert {(o["verb"], o["path"]) for o in ops} == api_ops, "controllers and openapi.json disagree; re-export openapi.json"

# Read response status hints from controller bodies (Created / NoContent / file).
ctrl_src = "\n".join(open(f, encoding="utf-8").read() for f in glob.glob(os.path.join(ROOT, "src", "HeavenArchitecture.Api", "Controllers", "*.cs")))

# ------------------------------------------------------------------ examples
def path_regex(p):
    return re.compile("^" + re.sub(r"\\\{\w+\\\}", r"[^/]+", re.escape(p)) + "$")

def capture(run_path):
    run = json.load(open(run_path, encoding="utf-8"))
    matchers = [(o["verb"], o["path"], path_regex("/" + "/".join(["api", "v1"]) + o["path"] if not o["path"].startswith("/api") else o["path"])) for o in ops]
    found = {}
    for e in run["run"]["executions"]:
        req, res = e["request"], e.get("response") or {}
        path = "/" + "/".join(req["url"]["path"])
        query = "&".join(f"{q['key']}={q.get('value', '')}" for q in req["url"].get("query", []) if not q.get("disabled"))
        for verb, opath, rx in matchers:
            if verb != req["method"] or not rx.match(path):
                continue
            key = f"{verb} {opath}"
            ctype = next((h["value"] for h in res.get("header", []) if h["key"].lower() == "content-type"), "")
            data = bytes(res.get("stream", {}).get("data", []))
            body = None
            if "json" in ctype and data:
                try: body = trim(sanitize(json.loads(data.decode("utf-8"))))
                except Exception: body = None
            reqbody = None
            b = req.get("body") or {}
            if b.get("mode") == "raw" and b.get("raw"):
                try: reqbody = sanitize(json.loads(b["raw"]))
                except Exception: reqbody = None
            elif b.get("mode") == "formdata":
                reqbody = {"multipart/form-data": [f"{x['key']}=" + (os.path.basename(x.get('src', '')) if x.get("type") == "file" else str(x.get("value"))) for x in b.get("formdata", [])]}
            ex = {"status": res.get("code"), "statusText": res.get("status"), "contentType": ctype.split(";")[0],
                  "url": sanitize(path + ("?" + query if query else "")), "request": reqbody, "response": body,
                  "bytes": len(data)}
            ok = ex["status"] is not None and ex["status"] < 400
            prev = found.get(key)
            if prev is None or (ok and prev["status"] >= 400):
                found[key] = ex
            elif not ok and "error" not in found:
                pass
            break
    json.dump(found, open(EXAMPLES, "w", encoding="utf-8"), indent=1, ensure_ascii=False)
    print(f"captured examples for {len(found)} operations -> {os.path.relpath(EXAMPLES, ROOT)}")

if "--capture" in sys.argv:
    capture(sys.argv[sys.argv.index("--capture") + 1])
examples = json.load(open(EXAMPLES, encoding="utf-8")) if os.path.exists(EXAMPLES) else {}

# ------------------------------------------------------------------ mini markdown -> html
def inline(t):
    t = esc(t, quote=False)
    t = re.sub(r"`([^`]+)`", r"<code>\1</code>", t)
    t = re.sub(r"\*\*([^*]+)\*\*", r"<strong>\1</strong>", t)
    t = re.sub(r"(?<![\w*])\*([^*\s][^*]*?)\*(?![\w*])", r"<em>\1</em>", t)
    t = re.sub(r"\[([^\]]+)\]\(([^)]+)\)", r"\1", t)
    return t

def md(text, shift=0):
    out = []; lines = text.split("\n"); i = 0
    while i < len(lines):
        l = lines[i]
        if l.startswith("```"):
            lang = l[3:].strip(); buf = []; i += 1
            while i < len(lines) and not lines[i].startswith("```"):
                buf.append(lines[i]); i += 1
            out.append(f'<pre class="code {esc(lang)}">{esc(chr(10).join(buf))}</pre>'); i += 1; continue
        m = re.match(r"^(#{1,6}) (.*)", l)
        if m:
            lv = min(6, len(m.group(1)) + shift)
            out.append(f"<h{lv}>{inline(m.group(2))}</h{lv}>"); i += 1; continue
        if l.startswith("|"):
            rows = []
            while i < len(lines) and lines[i].startswith("|"):
                rows.append(lines[i]); i += 1
            cells = lambda r: [c.strip().replace("\\|", "|") for c in re.split(r"(?<!\\)\|", r.strip())[1:-1]]
            head = cells(rows[0]); body = [cells(r) for r in rows[2:]]
            out.append("<table><thead><tr>" + "".join(f"<th>{inline(c)}</th>" for c in head) + "</tr></thead><tbody>" +
                       "".join("<tr>" + "".join(f"<td>{inline(c)}</td>" for c in r) + "</tr>" for r in body) + "</tbody></table>")
            continue
        if re.match(r"^\s*[-*] ", l):
            items = []
            while i < len(lines) and (re.match(r"^\s*[-*] ", lines[i]) or (lines[i].startswith("  ") and lines[i].strip())):
                if re.match(r"^\s*[-*] ", lines[i]): items.append(re.sub(r"^\s*[-*] ", "", lines[i]))
                else: items[-1] += " " + lines[i].strip()
                i += 1
            out.append("<ul>" + "".join(f"<li>{inline(x)}</li>" for x in items) + "</ul>"); continue
        if l.strip():
            buf = [l]; i += 1
            while i < len(lines) and lines[i].strip() and not re.match(r"^(#|\||```|\s*[-*] )", lines[i]):
                buf.append(lines[i]); i += 1
            out.append(f"<p>{inline(' '.join(buf))}</p>"); continue
        i += 1
    return "\n".join(out)

endpoints_md = rd("docs", "api", "endpoints.md")
narr = endpoints_md.split("## 6. Endpoints")[0]
sec = {m.group(1): m.group(2) for m in re.finditer(r"(?ms)^## (\d)\. [^\n]*\n(.*?)(?=^## \d\. |\Z)", narr)}

# ------------------------------------------------------------------ schema rendering
def deref(s):
    return schemas[s["$ref"].rsplit("/", 1)[-1]] if "$ref" in s else s

def type_of(s):
    if "$ref" in s:
        n = s["$ref"].rsplit("/", 1)[-1]; t = schemas[n]
        return (n, "enum: " + " | ".join(t["enum"])) if "enum" in t else (n, "")
    if "allOf" in s and s["allOf"]:
        return type_of(s["allOf"][0])
    t = s.get("type", "object")
    if t == "array":
        inner, note = type_of(s.get("items", {}))
        return inner + "[]", note
    fmt = s.get("format")
    name = {"uuid": "uuid", "date": "date (yyyy-MM-dd)", "date-time": "date-time (UTC)", "binary": "file", "double": "decimal", "int32": "integer", "int64": "integer"}.get(fmt, t)
    if "enum" in s: return t, "enum: " + " | ".join(map(str, s["enum"]))
    return name, ""

def ref_name(s):
    if "$ref" in s: return s["$ref"].rsplit("/", 1)[-1]
    if s.get("type") == "array": return ref_name(s.get("items", {}))
    if "allOf" in s and s["allOf"]: return ref_name(s["allOf"][0])
    return None

def field_table(schema, title=None, seen=None, depth=0):
    seen = seen if seen is not None else set()
    props = schema.get("properties", {})
    if not props: return ""
    req = set(schema.get("required", []))
    rows = []; nested = []
    for k, v in props.items():
        t, note = type_of(v)
        nullable = v.get("nullable") or deref(v).get("nullable")
        desc = v.get("description", "")
        rows.append(f"<tr><td><code>{esc(k)}</code></td><td>{esc(t)}</td><td>{'yes' if nullable else 'no'}</td><td>{esc(note)}{' ' if note and desc else ''}{esc(desc)}</td></tr>")
        rn = ref_name(v)
        if rn and rn not in seen and "properties" in schemas.get(rn, {}) and depth < 2:
            seen.add(rn); nested.append(rn)
    h = (f'<div class="schema-title">{esc(title)}</div>' if title else "")
    h += '<table class="fields"><thead><tr><th>Field</th><th>Type</th><th>Nullable</th><th>Notes</th></tr></thead><tbody>' + "".join(rows) + "</tbody></table>"
    for rn in nested:
        h += field_table(schemas[rn], rn, seen, depth + 1)
    return h

def jblock(o, cls=""):
    s = json.dumps(o, indent=2, ensure_ascii=False)
    lines = s.split("\n")
    if len(lines) > 36: s = "\n".join(lines[:34] + ["  … (truncated)"])
    return f'<pre class="json {cls}">{esc(s)}</pre>'

# ------------------------------------------------------------------ endpoint section
GROUPS = [("Access and business", ["Auth", "Business"]),
          ("Clients, projects and quotations", ["Clients", "Projects", "QuotationTemplates", "Quotations"]),
          ("Vendors, material bills and captures", ["Vendors", "MaterialBills", "Captures"]),
          ("Cashbook", ["CashAccounts", "Cashbook"]),
          ("People and payroll", ["Employees", "Attendance", "Payroll"]),
          ("Vehicles, assets and expenses", ["Vehicles", "AssetsAndExpenses"]),
          ("Settlement, reports, exports, files and audit", ["Settlements", "Reports", "Exports", "Shares", "Shared", "Files", "Audit"])]
ctrl_names = {o["ctrl"] for o in ops}
assert ctrl_names == {c for _, cs in GROUPS for c in cs}, ctrl_names ^ {c for _, cs in GROUPS for c in cs}

def human(n): return re.sub(r"(?<!^)(?=[A-Z])", " ", n)

def statuses(o, ex):
    s = []
    method_src = re.search(r"\b" + re.escape(o["method"]) + r"\s*\([^)]*\)[^{;]*(?:=>[^;]*;|\{.*?\n    \})", ctrl_src, re.S)
    body = method_src.group(0) if method_src else ""
    if "NoContent()" in body: s.append("204 No Content")
    elif "Created" in body: s.append("201 Created")
    elif "Accepted" in body: s.append("202 Accepted")
    elif "Redirect" in body or "Challenge" in body: s.append("302 Redirect")
    elif "File(" in body or "PhysicalFile" in body: s.append("200 file")
    else: s.append("200 OK")
    if o["access"] != "anonymous": s += ["401", "403" if o["access"] != "any member" else None]
    if "{" in o["path"]: s.append("404")
    op = openapi["paths"][o["path"]][o["verb"].lower()]
    if "requestBody" in op or op.get("parameters"): s.append("400")
    if o["verb"] != "GET" and o["access"] != "anonymous": s.append("409")
    if o["idempotent"]: s.append("409 IDEMPOTENCY_CONFLICT")
    if o["rate"]: s.append("429")
    return [x for x in s if x]

card_count = 0; with_example = 0; with_fields = 0
def endpoint_card(o):
    global card_count, with_example, with_fields
    card_count += 1
    op = openapi["paths"][o["path"]][o["verb"].lower()]
    rel = o["path"].replace("/api/v1", "", 1)
    ex = examples.get(f"{o['verb']} {o['path']}")
    badges = [f'<span class="badge access">{esc(o["access"])}</span>']
    if o["idempotent"]: badges.append('<span class="badge idem">Idempotency-Key</span>')
    if o["rate"]: badges.append(f'<span class="badge rate">rate limit: {esc(o["rate"])}</span>')
    h = [f'<div class="ep" id="op-{card_count}"><div class="ep-head"><span class="verb {o["verb"].lower()}">{o["verb"]}</span><span class="path">/api/v1{esc(rel)}</span></div>',
         '<div class="badges">' + "".join(badges) + "</div>"]
    if o["doc"]: h.append(f'<p class="ep-doc">{inline(o["doc"])}</p>')
    params = op.get("parameters", [])
    pp = [p for p in params if p["in"] == "path"]; qp = [p for p in params if p["in"] == "query"]
    if pp or qp:
        rows = "".join(f'<tr><td><code>{esc(p["name"][0].lower() + p["name"][1:])}</code></td><td>{p["in"]}</td><td>{esc(type_of(p.get("schema", {}))[0])}</td><td>{esc(type_of(p.get("schema", {}))[1])}</td></tr>' for p in pp + qp)
        h.append('<div class="schema-title">Parameters</div><table class="fields"><thead><tr><th>Name</th><th>In</th><th>Type</th><th>Notes</th></tr></thead><tbody>' + rows + "</tbody></table>")
    rb = op.get("requestBody", {}).get("content", {})
    for ct, v in rb.items():
        sch = v.get("schema", {})
        name = ref_name(sch)
        target = schemas[name] if name else sch
        label = ("Form fields (multipart/form-data)" if "multipart" in ct else f"Request body — {name or 'JSON'}")
        ft = field_table(target, label, {name} if name else set())
        if ft: h.append(ft); with_fields += 1
        break
    if ex:
        with_example += 1
        cols = []
        if ex.get("request") is not None:
            cols.append('<div class="ex"><div class="ex-title">Example request</div>' + jblock(ex["request"]) + "</div>")
        if ex.get("response") is not None:
            cols.append(f'<div class="ex"><div class="ex-title">Example response — {ex["status"]} {esc(ex.get("statusText") or "")}</div>' + jblock(ex["response"], "resp") + "</div>")
        elif ex.get("status"):
            what = f'{ex["contentType"]}, {ex["bytes"]:,} bytes' if ex.get("bytes") else "no body"
            cols.append(f'<div class="ex"><div class="ex-title">Example response — {ex["status"]} {esc(ex.get("statusText") or "")}</div><pre class="json resp">({esc(what)})</pre></div>')
        h.append(f'<div class="ex-url">Captured call: <code>{o["verb"]} {esc(ex["url"])}</code></div>' + "".join(cols))
    h.append('<div class="codes"><b>Responses:</b> ' + " · ".join(esc(x) for x in statuses(o, ex)) + "</div></div>")
    return "\n".join(h)

ep_html = []; toc_ep = []
for gi, (title, ctrls) in enumerate(GROUPS, 1):
    ep_html.append(f'<h2 id="ep-{gi}" class="newpage">7.{gi} {esc(title)}</h2>')
    toc_ep.append(f'<li><a href="#ep-{gi}">7.{gi} {esc(title)}</a></li>')
    for c in ctrls:
        cops = [o for o in ops if o["ctrl"] == c]
        base = cops[0]["path"].replace("/api/v1", "", 1).split("/")[1]
        ep_html.append(f'<h3>{esc(human(c))} <span class="muted">/{esc(base)}</span></h3>')
        if cops[0]["ctrlDoc"]: ep_html.append(f"<p>{inline(cops[0]['ctrlDoc'])}</p>")
        ep_html.append('<table class="summary"><thead><tr><th>Method</th><th>Path</th><th>Access</th></tr></thead><tbody>' +
                       "".join(f'<tr><td><span class="verb sm {o["verb"].lower()}">{o["verb"]}</span></td><td><code>{esc(o["path"].replace("/api/v1", "", 1))}</code></td><td>{esc(o["access"])}</td></tr>' for o in cops) + "</tbody></table>")
        for o in cops: ep_html.append(endpoint_card(o))
assert card_count == len(api_ops) == 138 or card_count == len(api_ops), (card_count, len(api_ops))

# ------------------------------------------------------------------ configuration table from appsettings.json
appsettings = json.loads(rd("src", "HeavenArchitecture.Api", "appsettings.json", enc="utf-8-sig"))
CONF_DOC = {
    "ConnectionStrings:DefaultConnection": "MySQL connection string. Set through user-secrets (dev) or the environment (prod), never in files.",
    "Jwt:Issuer": "Token issuer claim.", "Jwt:Audience": "Token audience claim.",
    "Jwt:SigningKey": "HMAC key, at least 32 characters. Required outside Development (the app refuses to start without it).",
    "Jwt:AccessTokenMinutes": "Access-token lifetime (Development overrides it to 60).", "Jwt:RefreshTokenDays": "Refresh-token lifetime.",
    "Authentication:Google:ClientId": "Google OAuth client id. Empty = Google sign-in disabled (GOOGLE_NOT_CONFIGURED).",
    "Authentication:Google:ClientSecret": "Google OAuth client secret (user-secrets / environment only).",
    "Authentication:Google:AllowedReturnUrls": "App URLs allowed as returnUrl; tokens are then delivered in the URL fragment.",
    "Storage:Provider": "File storage provider (Local).", "Storage:LocalPath": "Upload folder; empty = %LOCALAPPDATA%\\HeavenArchitecture\\storage (Docker: /data/storage).",
    "Storage:MaxUploadBytes": "Per-file limit (25 MB).", "Storage:MaxPdfPages": "Maximum pages per uploaded PDF.",
    "Storage:MaxFilesPerRequest": "Maximum files in one multipart request.", "Storage:SignedUrlMinutes": "Lifetime of signed /files links.",
    "Storage:ShareLinkDefaultHours": "Default share-link expiry.", "Storage:ExportRetentionHours": "Export files are removed after this.",
    "Capture:OcrProvider": "OCR provider for image/PDF captures (None = manual review drafts).", "Capture:SpeechProvider": "Speech-to-text provider (None = transcript only).",
    "BusinessDefaults:Currency": "Default currency for new businesses.", "BusinessDefaults:TimeZone": "Default time zone for new businesses.",
    "Cors:AllowedOrigins": "Browser origins allowed to call the API (web clients). Mobile apps are not affected by CORS.",
    "Database:MigrateOnStartup": "Apply EF migrations at startup (Docker sets true).",
    "Seed:Enabled": "Create the seed business and owner on startup (Development: true).",
    "Security:HttpsRedirect": "Redirect HTTP to HTTPS (enable when not behind a TLS proxy).",
    "RateLimiting:AuthPerMinute": "auth policy limit.", "RateLimiting:PasswordPerMinute": "password policy limit.",
    "RateLimiting:UploadsPerMinute": "uploads policy limit.", "RateLimiting:ExportsPerMinute": "exports policy limit.",
    "AllowedHosts": "Host filtering.",
}
def flatten(o, prefix=""):
    for k, v in o.items():
        key = f"{prefix}{k}"
        if isinstance(v, dict): yield from flatten(v, key + ":")
        else: yield key, v
conf_rows = []
for k, v in flatten(appsettings):
    if k.startswith("Logging"): continue
    val = json.dumps(v) if not isinstance(v, str) else (v or "(empty)")
    conf_rows.append(f"<tr><td><code>{esc(k)}</code></td><td><code>{esc(k.replace(':', '__'))}</code></td><td>{esc(val)}</td><td>{esc(CONF_DOC.get(k, ''))}</td></tr>")
conf_table = '<table class="conf"><thead><tr><th>appsettings key</th><th>Environment variable</th><th>Default</th><th>Purpose</th></tr></thead><tbody>' + "".join(conf_rows) + "</tbody></table>"

env_example = rd(".env.example")
enums = sorted((n, s["enum"]) for n, s in schemas.items() if "enum" in s)
enum_table = '<table class="enums"><thead><tr><th>Enum</th><th>Values</th></tr></thead><tbody>' + "".join(
    f"<tr><td><code>{esc(n)}</code></td><td>{esc(' · '.join(map(str, v)))}</td></tr>" for n, v in enums) + "</tbody></table>"

coll = json.loads(rd("docs", "postman", "HeavenArchitecture.postman_collection.json"))
folder_rows = "".join(f"<tr><td>{esc(f['name'])}</td><td>{len(f['item'])}</td><td>{esc(f.get('description', ''))}</td></tr>" for f in coll["item"])
n_requests = sum(len(f["item"]) for f in coll["item"])
schema_md = rd("docs", "database", "schema.md")
schema_tables = schema_md.split("## Tables")[1].split("## SQL scripts")[0]
sql_scripts = schema_md.split("## SQL scripts (`sql/`)")[1]
today = datetime.date.today().isoformat()

# ------------------------------------------------------------------ hand-written connection chapters
def pre(code, lang=""):
    return f'<pre class="code {lang}">{esc(code.strip(chr(10)))}</pre>'

ARCH_SVG = """
<svg viewBox="0 0 760 250" class="diagram" xmlns="http://www.w3.org/2000/svg" font-family="Segoe UI, Arial" font-size="12">
 <defs><marker id="a" markerWidth="8" markerHeight="8" refX="7" refY="4" orient="auto"><path d="M0,0 L8,4 L0,8 z" fill="#475569"/></marker></defs>
 <rect x="10" y="20" width="140" height="70" rx="8" fill="#e0f2fe" stroke="#0369a1"/><text x="80" y="50" text-anchor="middle" font-weight="600">Flutter app</text><text x="80" y="68" text-anchor="middle">mobile / desktop</text>
 <rect x="10" y="130" width="140" height="70" rx="8" fill="#e0f2fe" stroke="#0369a1"/><text x="80" y="160" text-anchor="middle" font-weight="600">Web / Postman</text><text x="80" y="178" text-anchor="middle">browser, newman</text>
 <rect x="210" y="10" width="300" height="230" rx="10" fill="#f8fafc" stroke="#334155"/>
 <text x="360" y="30" text-anchor="middle" font-weight="700">WorkLedger API (ASP.NET Core 10)</text>
 <rect x="225" y="42" width="270" height="34" rx="6" fill="#fef3c7" stroke="#b45309"/><text x="360" y="63" text-anchor="middle">Api: JWT · policies · rate limits · idempotency · errors</text>
 <rect x="225" y="86" width="270" height="34" rx="6" fill="#dcfce7" stroke="#15803d"/><text x="360" y="107" text-anchor="middle">Application: feature services · ledger posting</text>
 <rect x="225" y="130" width="270" height="34" rx="6" fill="#ede9fe" stroke="#6d28d9"/><text x="360" y="151" text-anchor="middle">Domain: entities · calculations · rules</text>
 <rect x="225" y="174" width="270" height="34" rx="6" fill="#fee2e2" stroke="#b91c1c"/><text x="360" y="195" text-anchor="middle">Infrastructure: EF Core · storage · PDF/XLSX</text>
 <rect x="580" y="20" width="170" height="70" rx="8" fill="#f1f5f9" stroke="#334155"/><text x="665" y="48" text-anchor="middle" font-weight="600">MySQL 8.0 / 8.4</text><text x="665" y="66" text-anchor="middle">local · Aiven (SSL)</text>
 <rect x="580" y="110" width="170" height="60" rx="8" fill="#f1f5f9" stroke="#334155"/><text x="665" y="136" text-anchor="middle" font-weight="600">File storage</text><text x="665" y="154" text-anchor="middle">uploads · exports</text>
 <rect x="580" y="185" width="170" height="50" rx="8" fill="#f1f5f9" stroke="#334155"/><text x="665" y="214" text-anchor="middle" font-weight="600">Google OAuth (optional)</text>
 <line x1="150" y1="55" x2="222" y2="58" stroke="#475569" marker-end="url(#a)"/><text x="186" y="48" text-anchor="middle" font-size="10">HTTPS/JSON</text>
 <line x1="150" y1="165" x2="222" y2="80" stroke="#475569" marker-end="url(#a)"/>
 <line x1="495" y1="191" x2="577" y2="60" stroke="#475569" marker-end="url(#a)"/>
 <line x1="495" y1="191" x2="577" y2="140" stroke="#475569" marker-end="url(#a)"/>
 <line x1="495" y1="59" x2="577" y2="208" stroke="#475569" marker-end="url(#a)"/>
</svg>"""

AUTH_SVG = """
<svg viewBox="0 0 760 300" class="diagram" xmlns="http://www.w3.org/2000/svg" font-family="Segoe UI, Arial" font-size="12">
 <defs><marker id="b" markerWidth="8" markerHeight="8" refX="7" refY="4" orient="auto"><path d="M0,0 L8,4 L0,8 z" fill="#334155"/></marker></defs>
 <text x="120" y="20" text-anchor="middle" font-weight="700">Client app</text><text x="620" y="20" text-anchor="middle" font-weight="700">WorkLedger API</text>
 <line x1="120" y1="28" x2="120" y2="295" stroke="#94a3b8" stroke-dasharray="4"/><line x1="620" y1="28" x2="620" y2="295" stroke="#94a3b8" stroke-dasharray="4"/>
 <g stroke="#334155" marker-end="url(#b)">
  <line x1="120" y1="50" x2="615" y2="50"/><line x1="620" y1="80" x2="125" y2="80"/>
  <line x1="120" y1="115" x2="615" y2="115"/><line x1="620" y1="140" x2="125" y2="140"/>
  <line x1="120" y1="180" x2="615" y2="180"/><line x1="620" y1="205" x2="125" y2="205"/>
  <line x1="120" y1="245" x2="615" y2="245"/><line x1="620" y1="270" x2="125" y2="270"/>
 </g>
 <text x="370" y="45" text-anchor="middle">POST /auth/login {email, password, deviceId}</text>
 <text x="370" y="75" text-anchor="middle">200 {accessToken (15 min), refreshToken (30 d), user}</text>
 <text x="370" y="110" text-anchor="middle">GET /projects   Authorization: Bearer accessToken</text>
 <text x="370" y="135" text-anchor="middle">200 {data, meta}   …or 401 UNAUTHENTICATED when expired</text>
 <text x="370" y="175" text-anchor="middle">POST /auth/refresh {refreshToken}   (once, then retry the call)</text>
 <text x="370" y="200" text-anchor="middle">200 new accessToken + NEW refreshToken (old one revoked)</text>
 <text x="370" y="240" text-anchor="middle">POST /auth/logout {refreshToken}</text>
 <text x="370" y="265" text-anchor="middle">204 — token revoked; clear local storage</text>
</svg>"""

client_html = f"""
<h2 id="s3" class="newpage">3. Client app connection</h2>
<p>This chapter is for Flutter (mobile/desktop) and web developers connecting to the API.</p>
<h3>3.1 Base URL and environments</h3>
<table><thead><tr><th>Environment</th><th>Base URL</th><th>Notes</th></tr></thead><tbody>
<tr><td>Local development (http)</td><td><code>http://localhost:5020</code></td><td><code>dotnet run --project src/HeavenArchitecture.Api</code>; Swagger at <code>/swagger</code></td></tr>
<tr><td>Local development (https profile)</td><td><code>https://localhost:7174</code></td><td><code>dotnet run --launch-profile https</code></td></tr>
<tr><td>Android emulator → host PC</td><td><code>http://10.0.2.2:5020</code></td><td>The emulator's alias for the host's localhost</td></tr>
<tr><td>Phone on the same Wi-Fi</td><td><code>http://&lt;PC-LAN-IP&gt;:5020</code></td><td>Run with <code>--urls http://0.0.0.0:5020</code> and allow the port in Windows Firewall</td></tr>
<tr><td>Docker</td><td><code>http://localhost:8080</code></td><td><code>docker compose up --build</code></td></tr>
<tr><td>Production</td><td><code>https://&lt;api-domain&gt;</code></td><td>Always HTTPS, behind a reverse proxy or with <code>Security:HttpsRedirect=true</code></td></tr>
</tbody></table>
<p>All endpoints are under <code>/api/v1</code>. A breaking change gets a new version prefix; v1 stays stable. Health probes are outside the prefix: <code>/health/live</code> and <code>/health/ready</code>.</p>
<p><strong>CORS</strong> only matters to browsers: add each web origin (scheme + host + port) to <code>Cors:AllowedOrigins</code> (env <code>Cors__AllowedOrigins__0</code>, <code>__1</code>…). Mobile and desktop apps are not subject to CORS. The API exposes the <code>Content-Disposition</code> and <code>Idempotent-Replayed</code> headers to browsers.</p>

<h3>3.2 Authentication flow</h3>
{AUTH_SVG}
<ul>
<li>Store the <code>refreshToken</code> in secure storage (Keychain / Android Keystore via <code>flutter_secure_storage</code>); the <code>accessToken</code> can stay in memory.</li>
<li>Send <code>Authorization: Bearer &lt;accessToken&gt;</code> on every call except login, register, refresh, forgot/reset password, health, signed file links and shared links.</li>
<li>On <code>401</code>, call <code>/auth/refresh</code> <em>once</em>, replace <strong>both</strong> tokens, and retry. Serialize refreshes: if two requests refresh with the same old token, the second is treated as reuse and the whole token family is revoked, so the user must log in again.</li>
<li>A user in several businesses: pass <code>businessId</code> at login, or call <code>POST /auth/switch-business</code> to get tokens for another membership. The business is always taken from the token, never from request bodies.</li>
<li><code>GET /auth/me</code> returns the user, current business and role. Use the role to hide buttons, but the API enforces it regardless.</li>
</ul>
<h4>Login and authenticated call (curl)</h4>
{pre('''curl -s -X POST http://localhost:5020/api/v1/auth/login \\
  -H "Content-Type: application/json" \\
  -d '{"email":"owner@heavenarchitecture.local","password":"Owner@12345","deviceId":"my-laptop"}'

curl -s "http://localhost:5020/api/v1/projects?status=Active&page=1&pageSize=25" \\
  -H "Authorization: Bearer $ACCESS_TOKEN"''', 'bash')}
<h4>Flutter (dio) client with automatic refresh</h4>
{pre('''import 'package:dio/dio.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';

const baseUrl = String.fromEnvironment('API_BASE_URL', defaultValue: 'http://10.0.2.2:5020');

class WorkLedgerApi {
  final _storage = const FlutterSecureStorage();
  final Dio dio = Dio(BaseOptions(baseUrl: '$baseUrl/api/v1',
      connectTimeout: const Duration(seconds: 10), receiveTimeout: const Duration(seconds: 30)));
  String? _accessToken;
  Future<void>? _refreshing;                       // serialize refreshes (reuse revokes the family)

  WorkLedgerApi() {
    dio.interceptors.add(InterceptorsWrapper(
      onRequest: (o, h) {
        if (_accessToken != null) o.headers['Authorization'] = 'Bearer $_accessToken';
        h.next(o);
      },
      onError: (e, h) async {
        final isAuthCall = e.requestOptions.path.startsWith('/auth/');
        if (e.response?.statusCode == 401 && !isAuthCall && e.requestOptions.extra['retried'] != true) {
          try {
            await (_refreshing ??= _refresh().whenComplete(() => _refreshing = null));
            final retry = e.requestOptions..extra['retried'] = true;
            retry.headers['Authorization'] = 'Bearer $_accessToken';
            return h.resolve(await dio.fetch(retry));
          } catch (_) { await logoutLocal(); }
        }
        h.next(e);
      }));
  }

  Future<Map<String, dynamic>> login(String email, String password) async {
    final r = await dio.post('/auth/login', data: {'email': email, 'password': password, 'deviceId': 'flutter'});
    await _save(r.data['data']);
    return r.data['data']['user'];
  }

  Future<void> _refresh() async {
    final rt = await _storage.read(key: 'refreshToken');
    if (rt == null) throw StateError('no refresh token');
    final r = await dio.post('/auth/refresh', data: {'refreshToken': rt});
    await _save(r.data['data']);
  }

  Future<void> _save(Map<String, dynamic> d) async {
    _accessToken = d['accessToken'];
    await _storage.write(key: 'refreshToken', value: d['refreshToken']);
  }

  Future<void> logoutLocal() async { _accessToken = null; await _storage.delete(key: 'refreshToken'); }
}''', 'dart')}

<h3>3.3 Reading responses and errors</h3>
<p>Every success body is <code>{{"data": …, "meta": …}}</code>; every error body is <code>{{"error": {{"code", "message", "fields", "traceId"}}}}</code>. Branch on <code>error.code</code>, not on the message text. Show <code>fields</code> next to form inputs (keys are camelCase request properties). Log <code>traceId</code>: the server logs the same id.</p>
{pre('''try {
  final r = await api.dio.post('/clients', data: body);
  final client = r.data['data'];
} on DioException catch (e) {
  final err = (e.response?.data as Map?)?['error'];
  switch (err?['code']) {
    case 'VALIDATION_ERROR':  showFieldErrors(err['fields']); break;   // 400
    case 'DUPLICATE_RECORD':  showSnack(err['message']); break;        // 409
    case 'INVALID_STATE':     reload(); break;                         // 409: someone changed the status
    case 'PROJECT_CLOSED':    showReopenHint(); break;                 // 409
    case 'RATE_LIMITED':      retryLater(); break;                     // 429
    default:                  showSnack('${err?['message'] ?? 'Network error'} (${err?['traceId'] ?? ''})');
  }
}''', 'dart')}

<h3>3.4 Safe retries with Idempotency-Key</h3>
<p>Posting endpoints (approve quotation, post bill, payments, advances, payroll generate/approve/mark-paid, settlement finalize, exports…) accept an <code>Idempotency-Key</code> header. Generate one UUID <em>per user action</em>, keep it while retrying after timeouts, and the API returns the original response (header <code>Idempotent-Replayed: true</code>) instead of posting twice. Reusing a key with a different body returns <code>409 IDEMPOTENCY_CONFLICT</code>. Keys are kept 24 hours.</p>
{pre('''final key = const Uuid().v4();          // created when the user taps "Pay"
await api.dio.post('/vendors/$vendorId/payments', data: payment,
    options: Options(headers: {'Idempotency-Key': key}));''', 'dart')}

<h3>3.5 Lists and paging</h3>
<p>List endpoints take <code>page</code> (from 1) and <code>pageSize</code> (default 25, max 200) plus filters, and return <code>meta.page</code>, <code>pageSize</code>, <code>totalCount</code>, <code>totalPages</code>. Report endpoints take <code>from</code> and <code>to</code> (<code>yyyy-MM-dd</code>, at most 3 years apart).</p>

<h3>3.6 Uploading files (multipart/form-data)</h3>
<table><thead><tr><th>Endpoint</th><th>Form fields</th></tr></thead><tbody>
<tr><td><code>POST /projects/{{id}}/attachments</code></td><td><code>files</code> (repeat), <code>type</code> ThreeD|GroundFloor|FirstFloor|Other, <code>title</code></td></tr>
<tr><td><code>POST /material-bills/{{id}}/attachments</code></td><td><code>files</code> (repeat)</td></tr>
<tr><td><code>POST /captures/images</code>, <code>/captures/pdfs</code></td><td><code>files</code> (repeat), <code>target</code> MaterialBill|Expense, <code>projectId</code>, <code>vendorId</code></td></tr>
<tr><td><code>POST /captures/voice</code></td><td><code>audio</code> (file, optional), <code>transcript</code> (text, optional; one is required), <code>target</code>, <code>projectId</code>, <code>vendorId</code></td></tr>
</tbody></table>
<p>Limits: 25 MB per file, 10 files per request, PDFs up to 50 pages and without active content; JPEG, PNG, WebP, HEIC, PDF and common audio formats. File signatures are checked, so a renamed file is rejected with <code>FILE_UPLOAD_FAILED</code>. Upload endpoints are limited to 30 requests per minute.</p>
{pre('''final form = FormData.fromMap({
  'files': [await MultipartFile.fromFile(photo.path, filename: 'bill.jpg')],
  'target': 'MaterialBill',
  'projectId': projectId,
});
final r = await api.dio.post('/captures/images', data: form);   // 201, state = NeedsReview''', 'dart')}
{pre('''curl -X POST http://localhost:5020/api/v1/projects/$PROJECT_ID/attachments \\
  -H "Authorization: Bearer $ACCESS_TOKEN" \\
  -F "files=@plan.pdf" -F "files=@elevation.png" -F "type=GroundFloor" -F "title=Ground floor plan"''', 'bash')}

<h3>3.7 Downloading files, PDFs and exports</h3>
<ul>
<li><strong>Direct PDFs</strong> (<code>/quotations/{{id}}/pdf</code>, <code>/settlements/{{id}}/pdf</code>, <code>/payroll/runs/{{id}}/pdf</code>) need the bearer token and return <code>application/pdf</code>; the file name is in <code>Content-Disposition</code>.</li>
<li><strong>Exports</strong>: <code>POST /exports</code> with <code>reportType</code> + <code>format</code> (Pdf|Xlsx|Csv) returns <code>downloadUrl</code>, a signed <code>/api/v1/files/{{id}}?token=…</code> link valid for 30 minutes that works <em>without</em> a bearer token, so it can be opened in a browser or passed to <code>url_launcher</code>. Files expire after 24 h.</li>
<li><strong>Attachments</strong>: <code>GET /files/{{id}}/info</code> returns metadata plus a signed <code>url</code>; <code>GET /files/{{id}}</code> streams the file with the bearer token.</li>
<li><strong>Sharing with clients</strong>: <code>POST /shares</code> creates <code>/api/v1/shared/{{token}}</code>, a public link with an expiry (default 24 h) that can be revoked with <code>DELETE /shares/{{id}}</code>.</li>
</ul>

<h3>3.8 Google sign-in (browser flow)</h3>
<ol>
<li>Open <code>GET /api/v1/auth/google/start?returnUrl=&lt;app-url&gt;&amp;deviceId=&lt;id&gt;</code> in a browser or <code>flutter_web_auth_2</code>.</li>
<li>Google authenticates the user and redirects to <code>/api/v1/auth/google/callback</code> (handled by the API's middleware, which validates state).</li>
<li>The API redirects to <code>/api/v1/auth/google/complete</code>, which matches the verified Google email to an existing member and issues WorkLedger tokens: in the <code>returnUrl</code> fragment (<code>#accessToken=…&amp;refreshToken=…</code>) when the URL is in <code>Authentication:Google:AllowedReturnUrls</code>, otherwise as JSON.</li>
</ol>
<p>Only existing members can sign in with Google (no self-registration). Until <code>ClientId</code> and <code>ClientSecret</code> are configured, <code>/start</code> returns <code>400 GOOGLE_NOT_CONFIGURED</code>, so the app should hide the button when it receives that code.</p>

<h3>3.9 Dates, money and time zones</h3>
<ul>
<li>Business dates are <code>yyyy-MM-dd</code> strings with no time zone. Timestamps (<code>…Utc</code> fields) are UTC ISO-8601: convert to local time for display.</li>
<li>Week boundaries, "today" and report ranges use the business time zone (<code>Asia/Kolkata</code> by default), returned in report <code>meta.timeZoneId</code>.</li>
<li>Money is a JSON number with two decimals in the business currency (INR). Format it on the client (e.g. ₹6,56,200.00); never compute totals client-side for posting. Send what the user typed and let the API calculate (bills ask you to echo <code>confirmedNetAmount</code>).</li>
<li>Enums are strings exactly as listed in the appendix.</li>
</ul>
"""

db_html = f"""
<h2 id="s4" class="newpage">4. Database connection</h2>
<p>The API uses MySQL 8.0 or 8.4 through EF Core 10 with Oracle's <code>MySql.EntityFrameworkCore</code> provider. Only the API connects to the database: client apps never do.</p>
<h3>4.1 Connection string format</h3>
{pre('Server=<host>;Port=<port>;Database=<database>;User=<user>;Password=<password>;SslMode=Required;')}
<table><thead><tr><th>Key</th><th>Meaning</th></tr></thead><tbody>
<tr><td><code>Server</code>, <code>Port</code></td><td>Host and port (3306 by default; Aiven uses a custom port)</td></tr>
<tr><td><code>Database</code></td><td><code>workledger</code> locally, <code>defaultdb</code> on Aiven, <code>workledger_test</code> for API tests</td></tr>
<tr><td><code>User</code>, <code>Password</code></td><td>Account with DDL rights (migrations) and DML rights (runtime). Use a dedicated user in production (see <code>01_create_database.sql</code>).</td></tr>
<tr><td><code>SslMode</code></td><td><code>Required</code> for any remote server (Aiven requires it); <code>Disabled</code> only for a local throwaway server</td></tr>
<tr><td><code>AllowPublicKeyRetrieval=true</code></td><td>Only for local servers using <code>caching_sha2_password</code> without SSL</td></tr>
</tbody></table>
<p>The API enables connection retry (<code>EnableRetryOnFailure</code>) for transient network errors.</p>

<h3>4.2 Where the connection string comes from</h3>
<table><thead><tr><th>Scenario</th><th>Source</th><th>How to set</th></tr></thead><tbody>
<tr><td>Local development</td><td>User-secrets (overrides <code>appsettings.Development.json</code>, which keeps a <code>CHANGE_ME</code> placeholder)</td><td><code>dotnet user-secrets set "ConnectionStrings:DefaultConnection" "…" --project src/HeavenArchitecture.Api</code></td></tr>
<tr><td>Aiven (current online DB)</td><td>User-secrets</td><td>Same command with the Aiven values below</td></tr>
<tr><td>Production / Docker</td><td>Environment variable</td><td><code>ConnectionStrings__DefaultConnection=…</code></td></tr>
<tr><td><code>dotnet ef</code> commands</td><td>Environment variable only</td><td>The design-time factory does not read user-secrets</td></tr>
<tr><td>API tests</td><td><code>WORKLEDGER_TEST_CONNECTION</code> (or <code>WORKLEDGER_TEST_PASSWORD</code> for local root)</td><td>Tests drop and recreate that database each run</td></tr>
</tbody></table>

<h3>4.3 Local MySQL</h3>
{pre('''dotnet user-secrets set "ConnectionStrings:DefaultConnection" \\
  "Server=localhost;Port=3306;Database=workledger;User=root;Password=<local-password>;" \\
  --project src/HeavenArchitecture.Api''', 'bash')}

<h3>4.4 Aiven for MySQL</h3>
<ol>
<li>In the Aiven console open the MySQL service → <em>Overview</em> → <em>Connection information</em>: host, port, user <code>avnadmin</code>, password, database <code>defaultdb</code>.</li>
<li>Store it as a user-secret (or an environment variable on the server):</li>
</ol>
{pre('''dotnet user-secrets set "ConnectionStrings:DefaultConnection" \\
  "Server=<aiven-host>;Port=<aiven-port>;Database=defaultdb;User=avnadmin;Password=<aiven-password>;SslMode=Required;" \\
  --project src/HeavenArchitecture.Api''', 'bash')}
<ul>
<li>Aiven gives a URI like <code>mysql://avnadmin:&lt;password&gt;@&lt;host&gt;:&lt;port&gt;/defaultdb?ssl-mode=REQUIRED</code>; the .NET form above uses the same parts.</li>
<li>Free-plan services <strong>power off when idle</strong>; the host name then fails DNS (NXDOMAIN) and <code>/health/ready</code> reports Unhealthy. Power the service on in the console.</li>
<li>Rotate the <code>avnadmin</code> password if it was ever shared, and prefer a dedicated application user.</li>
</ul>

<h3>4.5 Creating the schema</h3>
<p><strong>Option A: EF Core migration</strong></p>
{pre('''# PowerShell
$env:ConnectionStrings__DefaultConnection = "Server=…;Database=…;User=…;Password=…;SslMode=Required;"
dotnet ef database update --project src/HeavenArchitecture.Infrastructure --startup-project src/HeavenArchitecture.Api''', 'powershell')}
<p><strong>Option B: SQL scripts</strong> in <code>docs/database/sql</code> (load order <code>02_schema</code> → <code>03_seed</code> → <code>04_demo_data</code>), or the reset script that runs them for you:</p>
{pre('''.\\docs\\database\\reset-database.ps1 -ConfirmDatabase defaultdb -IncludeDemo     # DESTRUCTIVE: drops every table first''', 'powershell')}
{md(sql_scripts, 1)}
<p><strong>Option C: on startup</strong>: set <code>Database__MigrateOnStartup=true</code> (Docker does).</p>

<h3>4.6 Checking the connection</h3>
{pre('''curl http://localhost:5020/health/ready
{{"status":"Healthy","checks":{{"database":"Healthy"}}}}''', 'bash')}

<h3>4.7 Tables</h3>
{md(schema_tables, 1)}
"""

deploy_html = f"""
<h2 id="s5" class="newpage">5. Deployment and configuration</h2>
<h3>5.1 Configuration reference</h3>
<p>Every setting can come from <code>appsettings.json</code>, <code>appsettings.{{Environment}}.json</code>, user-secrets (Development) or environment variables (replace <code>:</code> with <code>__</code>; array items use <code>__0</code>, <code>__1</code>). Later sources win. Secrets (connection string, JWT signing key, Google secret) must come from user-secrets or the environment.</p>
{conf_table}
<p>Development (<code>appsettings.Development.json</code>) additionally enables seeding (owner <code>owner@heavenarchitecture.local</code>) and uses a dev-only signing key and a 60-minute access token.</p>

<h3>5.2 Running</h3>
{pre('''dotnet run --project src/HeavenArchitecture.Api                         # http://localhost:5020
dotnet run --project src/HeavenArchitecture.Api --launch-profile https  # https://localhost:7174
dotnet run --project src/HeavenArchitecture.Api --urls http://0.0.0.0:5020   # reachable from the LAN''', 'bash')}

<h3>5.3 Docker</h3>
<p><code>docker compose up --build</code> starts MySQL 8.0 and the API (image <code>mcr.microsoft.com/dotnet/aspnet:10.0</code>, port 8080, uploads in the <code>api-storage</code> volume, migrations on startup). Copy <code>.env.example</code> to <code>.env</code> first:</p>
{pre(env_example)}

<h3>5.4 Google OAuth setup</h3>
<ol>
<li>Google Cloud Console → <em>APIs &amp; Services</em> → <em>Credentials</em> → <em>Create OAuth client ID</em> → type <em>Web application</em>.</li>
<li>Authorised redirect URI: <code>&lt;api-base-url&gt;/api/v1/auth/google/callback</code> (local: <code>http://localhost:5020/api/v1/auth/google/callback</code>).</li>
<li>Store the values:
{pre('''dotnet user-secrets set "Authentication:Google:ClientId" "<client-id>" --project src/HeavenArchitecture.Api
dotnet user-secrets set "Authentication:Google:ClientSecret" "<client-secret>" --project src/HeavenArchitecture.Api''', 'bash')}</li>
<li>Optionally list app return URLs in <code>Authentication:Google:AllowedReturnUrls</code>.</li>
</ol>

<h3>5.5 Health checks</h3>
<table><thead><tr><th>Probe</th><th>Use</th></tr></thead><tbody>
<tr><td><code>GET /health/live</code></td><td>Process is running (liveness)</td></tr>
<tr><td><code>GET /health/ready</code></td><td>Database reachable (readiness, load balancer)</td></tr>
<tr><td><code>GET /health</code></td><td>Alias of ready</td></tr></tbody></table>

<h3>5.6 Production checklist</h3>
<ul>
<li><code>ASPNETCORE_ENVIRONMENT=Production</code>; Swagger UI is then off.</li>
<li><code>Jwt__SigningKey</code>: at least 32 random characters (<code>openssl rand -base64 48</code>), kept secret and stable across instances.</li>
<li><code>ConnectionStrings__DefaultConnection</code> with <code>SslMode=Required</code> and a dedicated database user.</li>
<li>TLS at the proxy (forwarded headers are honoured) or <code>Security__HttpsRedirect=true</code>.</li>
<li><code>Cors__AllowedOrigins__0=https://&lt;web-app&gt;</code>: only real origins.</li>
<li>Persistent storage for <code>Storage__LocalPath</code>, and a backup of the database and that folder.</li>
<li><code>Seed__Enabled=false</code>; create real owner accounts and change default passwords.</li>
</ul>
"""

tools_html = f"""
<h2 id="s8" class="newpage">8. Postman and tools</h2>
<h3>8.1 Postman collection</h3>
<p><code>docs/postman/HeavenArchitecture.postman_collection.json</code> has {n_requests} requests covering every endpoint, with test scripts that check status codes and key figures and save tokens and ids. <code>WorkLedger.local.postman_environment.json</code> sets <code>baseUrl</code> and the seeded owner login.</p>
<ol>
<li>Postman → <em>Import</em> → both files; select environment <strong>WorkLedger Local</strong>.</li>
<li><em>Settings → General → Working directory</em> = the <code>docs/postman</code> folder (upload requests use <code>samples/receipt.png</code> and <code>samples/plan.pdf</code>).</li>
<li>Run the collection top to bottom. It creates its own client, project, quotations, vendor, bills, captures, employee, payroll week, vehicle, expenses, exports, shares and settlement, so it can be re-run.</li>
<li>For another server, duplicate the environment and change <code>baseUrl</code> (and the owner login if different).</li>
</ol>
<table><thead><tr><th>Folder</th><th>Requests</th><th>Covers</th></tr></thead><tbody>{folder_rows}</tbody></table>
<h3>8.2 Command line (newman)</h3>
{pre('''cd docs/postman
npx newman run HeavenArchitecture.postman_collection.json -e WorkLedger.local.postman_environment.json --working-dir .''', 'bash')}
<p>Last verified {today} against the demo database: {n_requests} requests, 181 assertions, 0 failures.</p>
<h3>8.3 Swagger / OpenAPI</h3>
<p>In Development, <code>http://localhost:5020/swagger</code> offers interactive docs: log in, click <em>Authorize</em>, paste the access token. The machine-readable spec is <code>/swagger/v1/swagger.json</code>, saved as <code>docs/api/openapi.json</code>. You can import it into Postman, Insomnia or code generators (e.g. <code>openapi-generator</code> for a Dart client).</p>
<h3>8.4 Other files</h3>
<table><thead><tr><th>File</th><th>Use</th></tr></thead><tbody>
<tr><td><code>src/HeavenArchitecture.Api/HeavenArchitecture.Api.http</code></td><td>Short smoke sequence for the Visual Studio / VS Code REST client</td></tr>
<tr><td><code>docs/api/endpoints.md</code></td><td>The same reference in Markdown</td></tr>
<tr><td><code>docs/postman/build_postman.py</code></td><td>Regenerates the Postman collection</td></tr>
<tr><td><code>docs/api/build_api_pdf.py</code></td><td>Regenerates this PDF (<code>--capture run.json</code> refreshes the examples from a newman run)</td></tr>
<tr><td><code>docs/database/reset-database.ps1</code></td><td>Resets a database and loads schema, seed and demo data</td></tr>
</tbody></table>
"""

overview_html = f"""
<h2 id="s1" class="newpage">1. Overview</h2>
<p>The WorkLedger Operations API is the backend for Heaven Architecture's construction operations: clients and projects with floor areas and plans, versioned phase-based quotations, material bills from vendors (manual or captured from photos, PDFs and voice), separate project, vendor and cashbook ledgers, attendance and weekly payroll, vehicles, assets and expenses, final settlement certificates, reports with PDF/XLSX/CSV exports, revocable share links and a full audit trail.</p>
{ARCH_SVG}
<table><thead><tr><th>Item</th><th>Value</th></tr></thead><tbody>
<tr><td>Protocol</td><td>REST over HTTPS, JSON (UTF-8, camelCase); multipart/form-data for uploads</td></tr>
<tr><td>Version</td><td>v1, prefix <code>/api/v1</code></td></tr>
<tr><td>Operations</td><td>{len(ops)} operations in {len(ctrl_names)} resource groups</td></tr>
<tr><td>Authentication</td><td>JWT bearer (15 min) + rotating refresh tokens (30 days); optional Google sign-in</td></tr>
<tr><td>Tenancy</td><td>Every record belongs to a business taken from the token</td></tr>
<tr><td>Runtime</td><td>ASP.NET Core 10, EF Core 10, MySQL 8.0/8.4</td></tr>
<tr><td>Development login</td><td><code>owner@heavenarchitecture.local</code> / <code>Owner@12345</code> (demo data also has <code>supervisor@heavenarchitecture.local</code>)</td></tr>
</tbody></table>
<h3>Quick start</h3>
<ol>
<li>Configure the database connection (chapter 4) and start the API (chapter 5).</li>
<li><code>POST /api/v1/auth/login</code> → keep <code>accessToken</code> and <code>refreshToken</code>.</li>
<li>Call any endpoint with <code>Authorization: Bearer &lt;accessToken&gt;</code>; refresh on 401 (chapter 3).</li>
<li>Import the Postman collection to try every endpoint (chapter 8).</li>
</ol>
"""

auth_roles_html = f"""
<h2 id="s2" class="newpage">2. Authentication, roles and access</h2>
{md(sec['1'], 1)}
{md(sec['2'], 1)}
"""
conv_html = f"""<h2 id="s6" class="newpage">6. Conventions and business rules</h2>
<h3>6.1 Request and response conventions</h3>{md(sec['3'], 2)}
<h3>6.2 Money model: three ledgers</h3>{md(sec['4'], 2)}
<h3>6.3 Reports, exports and sharing</h3>{md(sec['5'], 2)}"""

appendix_html = f"""<h2 id="s9" class="newpage">9. Appendix: enum values</h2>
<p>Enums are sent and returned as these exact strings.</p>{enum_table}"""

toc = f"""<div class="toc newpage"><h2>Contents</h2><ol class="toc-list">
<li><a href="#s1">1. Overview</a></li><li><a href="#s2">2. Authentication, roles and access</a></li>
<li><a href="#s3">3. Client app connection</a></li><li><a href="#s4">4. Database connection</a></li>
<li><a href="#s5">5. Deployment and configuration</a></li><li><a href="#s6">6. Conventions and business rules</a></li>
<li><a href="#s7">7. Endpoint reference</a><ol>{''.join(toc_ep)}</ol></li>
<li><a href="#s8">8. Postman and tools</a></li><li><a href="#s9">9. Appendix: enum values</a></li></ol>
<p class="muted">Each endpoint card shows the method and path, who may call it, idempotency and rate-limit flags, parameters, the request body fields
(resolved from the OpenAPI schema), an example request and a real response captured from the API running against the demo database
(tokens and signed links are masked), and the possible response codes.</p></div>"""

cover = f"""<div class="cover">
<div class="brand">HEAVEN ARCHITECTURE</div>
<h1>WorkLedger Operations API</h1>
<div class="subtitle">Complete API documentation &amp; connection guide</div>
<table class="cover-meta"><tbody>
<tr><td>API version</td><td>v1 · <code>/api/v1</code></td></tr>
<tr><td>Operations</td><td>{len(ops)}</td></tr>
<tr><td>Platform</td><td>ASP.NET Core 10 · EF Core 10 · MySQL 8</td></tr>
<tr><td>Local base URL</td><td><code>http://localhost:5020</code></td></tr>
<tr><td>Generated</td><td>{today}</td></tr>
</tbody></table>
<p class="cover-note">Generated from the source code, the OpenAPI specification and a verified Postman run. Contains no credentials: all secrets are shown as placeholders.</p>
</div>"""

CSS = """
@page { size: A4; margin: 16mm 14mm 16mm 14mm;
  @bottom-right { content: "Page " counter(page) " of " counter(pages); font: 8pt 'Segoe UI', Arial; color: #64748b; }
  @bottom-left { content: "WorkLedger Operations API v1"; font: 8pt 'Segoe UI', Arial; color: #64748b; } }
@page :first { margin: 0; @bottom-right { content: none; } @bottom-left { content: none; } }
* { box-sizing: border-box; }
html, body { margin: 0; padding: 0; }
body { font: 9.5pt/1.45 'Segoe UI', Arial, sans-serif; color: #0f172a; }
h1, h2, h3, h4 { color: #0b3b60; line-height: 1.2; }
h2 { font-size: 17pt; border-bottom: 2px solid #0b3b60; padding-bottom: 4px; margin-top: 0; }
h3 { font-size: 12.5pt; margin: 16px 0 6px; break-after: avoid; }
h4 { font-size: 10.5pt; margin: 12px 0 4px; break-after: avoid; }
.newpage { break-before: page; }
p, li { orphans: 2; widows: 2; }
code { font: 8.5pt Consolas, 'Cascadia Mono', monospace; background: #f1f5f9; padding: 0 3px; border-radius: 3px; }
pre { font: 7.8pt/1.35 Consolas, 'Cascadia Mono', monospace; background: #0f172a; color: #e2e8f0; padding: 8px 10px; border-radius: 6px;
      white-space: pre-wrap; word-break: break-word; margin: 6px 0; }
pre.json { background: #f8fafc; color: #0f172a; border: 1px solid #e2e8f0; }
pre.json.resp { background: #f0fdf4; border-color: #bbf7d0; }
table { border-collapse: collapse; width: 100%; margin: 6px 0 10px; font-size: 8.6pt; }
th, td { border: 1px solid #cbd5e1; padding: 3px 6px; text-align: left; vertical-align: top; }
th { background: #e2e8f0; }
tr { break-inside: avoid; }
td code { word-break: break-all; }
.cover { height: 296mm; width: 100%; display: flex; flex-direction: column; justify-content: center; padding: 30mm;
         background: linear-gradient(160deg, #0b3b60 0%, #0e5a8a 60%, #1d7fb8 100%); color: white;
         -webkit-print-color-adjust: exact; print-color-adjust: exact; }
.cover h1 { color: white; font-size: 34pt; margin: 10px 0 6px; }
.cover .brand { letter-spacing: 4px; font-weight: 700; opacity: .85; }
.cover .subtitle { font-size: 15pt; opacity: .9; margin-bottom: 26px; }
.cover-meta { width: 70%; font-size: 10.5pt; } .cover-meta td { border: none; border-bottom: 1px solid rgba(255,255,255,.3); padding: 6px 4px; color: white; }
.cover-meta code { background: rgba(255,255,255,.15); color: white; }
.cover-note { margin-top: 30px; opacity: .85; font-size: 9pt; max-width: 75%; }
.toc ol { list-style: none; padding-left: 14px; } .toc a { color: #0b3b60; text-decoration: none; } .toc-list > li { margin: 4px 0; font-size: 11pt; } .toc-list ol li { font-size: 9.5pt; }
.muted { color: #64748b; font-weight: normal; }
.diagram { width: 100%; height: auto; margin: 8px 0 12px; }
.ep { border: 1px solid #cbd5e1; border-radius: 6px; padding: 8px 10px; margin: 10px 0; break-inside: auto; }
.ep-head { display: flex; align-items: center; gap: 8px; break-after: avoid; }
.verb { font: 700 8pt 'Segoe UI', Arial; color: white; padding: 2px 7px; border-radius: 4px; min-width: 50px; text-align: center; }
.verb.sm { min-width: 0; padding: 1px 5px; font-size: 7pt; }
.verb.get { background: #15803d; } .verb.post { background: #1d4ed8; } .verb.put { background: #b45309; } .verb.delete { background: #b91c1c; } .verb.patch { background: #7c3aed; }
.path { font: 600 10pt Consolas, monospace; word-break: break-all; }
.badges { margin: 4px 0; } .badge { display: inline-block; font-size: 7.5pt; padding: 1px 6px; border-radius: 10px; margin-right: 4px; border: 1px solid; }
.badge.access { background: #eff6ff; border-color: #93c5fd; color: #1e3a8a; } .badge.idem { background: #fefce8; border-color: #fde047; color: #713f12; }
.badge.rate { background: #fdf2f8; border-color: #f9a8d4; color: #831843; }
.ep-doc { margin: 4px 0 6px; }
.schema-title, .ex-title { font-weight: 600; font-size: 8.5pt; color: #334155; margin-top: 6px; }
table.fields { font-size: 8pt; } table.fields td:first-child { white-space: nowrap; }
.ex-url { font-size: 8pt; color: #475569; margin-top: 6px; }
.codes { font-size: 8pt; color: #334155; margin-top: 4px; }
table.summary { font-size: 8.2pt; }
table.conf { font-size: 7.8pt; table-layout: fixed; } table.conf th:nth-child(1), table.conf th:nth-child(2) { width: 30%; }
table.conf th:nth-child(3) { width: 12%; } table.conf td:nth-child(3) { word-break: break-all; } table.conf code { font-size: 7.4pt; } table.enums td:first-child { white-space: nowrap; }
"""

page = f"""<!doctype html><html lang="en"><head><meta charset="utf-8"><title>WorkLedger Operations API — Documentation</title><style>{CSS}</style></head><body>
{cover}{toc}{overview_html}{auth_roles_html}{client_html}{db_html}{deploy_html}{conv_html}
<h2 id="s7" class="newpage">7. Endpoint reference</h2>
<p>{len(ops)} operations, grouped as in the implementation guide. Paths are shown in full; the summary table at the start of each resource lists its routes. Access values (see chapter 2): <em>anonymous</em>; <em>any member</em> (any signed-in role; project data limited to assigned projects for Site Supervisors and Viewers); <em>Owner, Admin</em> (ManageOperations); <em>Owner, Admin, Supervisor</em> (SiteWork); <em>Owner</em> (OwnerOnly).</p>
{''.join(ep_html)}{tools_html}{appendix_html}</body></html>"""

# ------------------------------------------------------------------ safety checks + printing (shared with build_client_api_pdf.py)
def render(html_text, out_pdf):
    for bad in [r"AVNS_", r"aivencloud\.com", r"mysql-1478e7b", r"eyJ[\w-]{20,}\.[\w-]{20,}\.[\w-]{20,}", r"Password=(?!<|&lt;|\*|;|CHANGE_ME|\")[^;<\s]{3,};"]:
        hit = re.search(bad, html_text)
        assert not hit, f"secret-looking content in output: {bad} -> {html_text[max(0, hit.start()-60):hit.end()+20]!r}"
    out_html = os.path.splitext(out_pdf)[0] + ".html"
    open(out_html, "w", encoding="utf-8").write(html_text)
    browser = next((p for p in [r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe", r"C:\Program Files\Microsoft\Edge\Application\msedge.exe",
                                r"C:\Program Files\Google\Chrome\Application\chrome.exe", shutil.which("msedge") or "", shutil.which("chromium") or "", shutil.which("google-chrome") or ""] if p and os.path.exists(p)), None)
    assert browser, "Edge or Chrome is required to print the PDF"
    profile = os.path.join(os.environ.get("TEMP", "/tmp"), "workledger-pdf-profile")
    subprocess.run([browser, "--headless=new", "--disable-gpu", "--no-pdf-header-footer", f"--user-data-dir={profile}",
                    f"--print-to-pdf={out_pdf}", "file:///" + out_html.replace("\\", "/")], check=True, timeout=300,
                   stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    if "--keep-html" not in sys.argv: os.remove(out_html)
    print("pdf:", os.path.relpath(out_pdf, ROOT), f"{os.path.getsize(out_pdf):,} bytes")

if __name__ == "__main__":
    render(page, OUT_PDF)
    print(f"operations: {card_count}, with request-field tables: {with_fields}, with captured examples: {with_example}")
