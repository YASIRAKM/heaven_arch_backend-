"""Builds docs/api/WorkLedger-Client-API-Documentation.pdf: the Clients API, its sub-APIs and every API connected to a client.

Reuses build_api_pdf.py (routes from controllers, OpenAPI schemas, captured examples, endpoint cards, printing).
Connections are derived, not hand-listed: an operation is connected to a client when its route is under /clients,
/projects, /quotations or /settlements, or when its request body or query accepts a projectId/clientId.

Usage (repo root):  python docs/api/build_client_api_pdf.py
"""
import json, os, re, sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import build_api_pdf as B  # noqa: E402  (builds the shared model; does not print the main PDF)

esc, inline, md = B.esc, B.inline, B.md
OUT_PDF = os.path.join(B.API_DIR, "WorkLedger-Client-API-Documentation.pdf")
ops = B.ops
by_key = {f"{o['verb']} {o['path']}": o for o in ops}

# ------------------------------------------------------------------ classify operations
def schema_fields(s, seen=None, depth=0):
    """All property names reachable from a schema (follows $ref / arrays, depth-limited)."""
    seen = seen or set(); names = set()
    if not s or depth > 3: return names
    if "$ref" in s:
        n = s["$ref"].rsplit("/", 1)[-1]
        if n in seen: return names
        seen.add(n); s = B.schemas[n]
    if s.get("type") == "array": return schema_fields(s.get("items"), seen, depth + 1)
    for k, v in s.get("properties", {}).items():
        names.add(k.lower()); names |= schema_fields(v, seen, depth + 1)
    return names

def link_fields(o):
    op = B.openapi["paths"][o["path"]][o["verb"].lower()]
    f = {p["name"].lower() for p in op.get("parameters", [])}
    for v in op.get("requestBody", {}).get("content", {}).values():
        f |= schema_fields(v.get("schema"))
    return f & {"projectid", "clientid"}

LEVELS = [
    ("L0", "Client APIs", "The client resource itself: list, read, create, update, delete or archive."),
    ("L1", "Client sub-APIs", "Nested under a client: the client's projects."),
    ("L2", "Project APIs (per client project)", "Everything addressed through /projects/{projectId}: details, plans, team, advances, ledger, quotations, settlement, reopen."),
    ("L3", "Project documents", "Quotations, quotation templates and settlements, addressed by their own id but always belonging to one project."),
    ("L4", "Connected operational APIs", "APIs that take a projectId/clientId, act on a record that stores one (bills, captures, attendance, vehicle transactions, expenses, vendor payments), or allocate labour to projects (payroll)."),
    ("L5", "Supporting APIs", "Files, exports, shares and audit used by the APIs above (plans, PDFs, statements, audit of client changes)."),
]
def family(p):
    """Resource family of a route: material-bills, captures, vehicles/{vehicleId}/transactions, vendors/{vendorId}/payments…"""
    seg = p.replace("/api/v1/", "", 1).split("/")
    return "/".join(seg[:3]) if seg[0] in ("vehicles", "vendors") and len(seg) > 2 else seg[0]

# Families whose records carry a projectId: once any create/update/filter takes projectId, every operation on that
# record (get, post, void, confirm…) is connected too. Reports/exports/cashbook are judged per operation.
PER_OPERATION = {"reports", "exports", "cashbook"}
linked_families = {family(o["path"]) for o in ops if link_fields(o)} - PER_OPERATION
# Payroll never takes a projectId, but paying a run allocates labour to projects through attendance.projectId.
INDIRECT = {"payroll/weeks/generate": "labour allocated from attendance.projectId when paid",
            "payroll/runs": "labour allocated from attendance.projectId when paid",
            "payroll/payments": "mark-paid posts LaborAllocation debits to each project"}

def level(o):
    p = o["path"]
    o["link"] = ""
    if p.startswith("/api/v1/clients/{clientId}/projects"): return "L1"
    if p.startswith("/api/v1/clients"): return "L0"
    if p.startswith("/api/v1/projects"): return "L2"
    if p.startswith(("/api/v1/quotations", "/api/v1/quotation-templates", "/api/v1/settlements")): return "L3"
    lf = link_fields(o)
    if lf:
        o["link"] = ", ".join(sorted({"projectid": "projectId", "clientid": "clientId"}[x] for x in lf)); return "L4"
    if family(p) in linked_families:
        o["link"] = "the record's projectId"; return "L4"
    for prefix, why in INDIRECT.items():
        if p.startswith("/api/v1/" + prefix):
            o["link"] = why; return "L4"
    if p.startswith(("/api/v1/files", "/api/v1/exports", "/api/v1/shares", "/api/v1/shared", "/api/v1/audit")): return "L5"
    return None

for o in ops: o["level"] = level(o)
connected = sorted((o for o in ops if o["level"]), key=lambda o: (o["level"], ops.index(o)))
not_connected = [o for o in ops if not o["level"]]
counts = {lv: sum(1 for o in connected if o["level"] == lv) for lv, *_ in LEVELS}

# What each connected API does to the client's project (keyed by path prefix; first match wins).
EFFECT = [
    ("POST /api/v1/projects/{projectId}/advances", "Project ledger <b>credit</b> (ClientAdvance) + cashbook inflow"),
    ("POST /api/v1/quotations/{quotationId}/approve", "Project ledger <b>credit</b> (QuotationApproved), once per version"),
    ("POST /api/v1/material-bills/{billId}/post", "Project ledger <b>debit</b> (MaterialCost) + vendor payable credit"),
    ("POST /api/v1/material-bills/{billId}/returns", "Project ledger <b>credit</b> (MaterialReturn) + vendor debit"),
    ("POST /api/v1/material-bills/{billId}/void", "Reversal of the bill's project and vendor entries (posted bills)"),
    ("POST /api/v1/material-bills", "Draft only; no ledger effect until posted"),
    ("POST /api/v1/captures/{captureId}/confirm", "Creates and posts the bill (MaterialCost debit) or records the expense (SiteExpense debit)"),
    ("POST /api/v1/captures", "Review draft only; nothing posted"),
    ("POST /api/v1/vendors/{vendorId}/payments", "Vendor debit + cashbook outflow; tagged to the project for reporting (no project cost)"),
    ("POST /api/v1/attendance", "Allocates the day's units to the project; becomes LaborAllocation debits when payroll is paid"),
    ("PUT /api/v1/attendance", "Changes the project allocation (only before the week's payroll is generated)"),
    ("POST /api/v1/payroll/payments/{paymentId}/mark-paid", "Project ledger <b>debits</b> (LaborAllocation) split by attendance units + cashbook outflow"),
    ("POST /api/v1/vehicles/{vehicleId}/transactions", "Expense with a project: project <b>debit</b> (VehicleCost) + cashbook outflow"),
    ("PUT /api/v1/vehicles/{vehicleId}/transactions", "Reverses and re-posts the allocation"),
    ("DELETE /api/v1/vehicles/{vehicleId}/transactions", "Reversal entries"),
    ("POST /api/v1/assets-and-expenses", "SiteExpense: project <b>debit</b> (SiteExpense) + cashbook outflow or vendor credit"),
    ("PUT /api/v1/assets-and-expenses", "Reverses and re-posts"),
    ("DELETE /api/v1/assets-and-expenses", "Reversal entries"),
    ("POST /api/v1/cashbook/entries", "Cashbook only; project tag for reporting"),
    ("POST /api/v1/settlements/{settlementId}/finalize", "Freezes the settlement, issues the PDF certificate, <b>closes</b> the project"),
    ("POST /api/v1/projects/{projectId}/reopen", "Reopens a closed project (Owner, reason audited)"),
    ("DELETE /api/v1/clients/{clientId}", "Deletes a client without projects; <b>archives</b> one with project history"),
    ("POST /api/v1/exports", "Read-only export (ProjectStatement, Quotation, Settlement, ProfitLoss…)"),
    ("GET /api/v1/reports", "Read-only figures from the ledgers"),
]
def effect(o):
    k = f"{o['verb']} {o['path']}"
    for prefix, text in EFFECT:
        if k.startswith(prefix): return text
    return "Read-only" if o["verb"] == "GET" else "Master data / status change; no ledger entry"

def access_cells(o):
    a = o["access"]
    full, assigned, no = "✔", "✔ assigned", "—"
    if a == "anonymous": return [full] * 4
    if a == "any member":
        scoped = o["level"] in ("L0", "L1", "L2", "L3", "L4")
        return [full, full, assigned if scoped else full, assigned if scoped else full]
    if a == "Owner, Admin": return [full, full, no, no]
    if a == "Owner, Admin, Supervisor": return [full, full, assigned, no]
    if a == "Owner": return [full, no, no, no]
    return ["?"] * 4

# ------------------------------------------------------------------ examples helpers
def ex(key): return B.examples.get(key)

def short(o, lines=14):
    s = json.dumps(o, indent=2, ensure_ascii=False).split("\n")
    if len(s) > lines: s = s[:lines - 1] + ["  … (truncated)"]
    return f'<pre class="json">{esc(chr(10).join(s))}</pre>'

def pick(d, keys):
    if not isinstance(d, dict): return d
    return {k: d[k] for k in keys if k in d}

JOURNEY = [
    ("Create the client", "POST /api/v1/clients", None, ["id", "name", "place", "phone", "projectCount"]),
    ("Create a project for the client", "POST /api/v1/clients/{clientId}/projects", None, ["id", "clientId", "clientName", "name", "totalSqft", "status"]),
    ("Upload plans (3D / floor plans)", "POST /api/v1/projects/{projectId}/attachments", None, None),
    ("Assign a Site Supervisor", "POST /api/v1/projects/{projectId}/assignments", None, None),
    ("Quotation from the sample template", "POST /api/v1/projects/{projectId}/quotations", None, ["id", "quotationNumber", "version", "status", "totalLabor", "totalMaterialsAndDesign", "grandTotal"]),
    ("Submit and approve (credit ₹6,56,200)", "POST /api/v1/quotations/{quotationId}/approve", None, ["id", "quotationNumber", "status", "grandTotal", "approvedAtUtc"]),
    ("Variation (additional quotation)", "POST /api/v1/quotations/{quotationId}/approve", "variation", None),
    ("Record the client's advance", "POST /api/v1/projects/{projectId}/advances", None, None),
    ("Material bill posted to the project", "POST /api/v1/material-bills/{billId}/post", None, ["id", "billNumber", "status", "netAmount", "postedAtUtc"]),
    ("Site labour: attendance on the project", "POST /api/v1/attendance", None, None),
    ("Payroll paid → labour cost allocated", "POST /api/v1/payroll/payments/{paymentId}/mark-paid", None, None),
    ("Vehicle cost allocated to the project", "POST /api/v1/vehicles/{vehicleId}/transactions", None, None),
    ("Project ledger", "GET /api/v1/projects/{projectId}/ledger", None, None),
    ("Project statement (report)", "GET /api/v1/reports/projects/{projectId}/statement", None, None),
    ("Settlement preview", "GET /api/v1/projects/{projectId}/settlement-preview", None, None),
    ("Finalize settlement → project closed", "POST /api/v1/settlements/{settlementId}/finalize", None, ["id", "settlementNumber", "status", "netAmount", "direction"]),
    ("Reopen (Owner, with reason)", "POST /api/v1/projects/{projectId}/reopen", None, None),
    ("Archive the client", "DELETE /api/v1/clients/{clientId}", None, None),
]
def journey_html():
    rows = []
    for i, (title, key, _, keep) in enumerate(JOURNEY, 1):
        o = by_key.get(key); e = ex(key)
        assert o, key
        resp = e.get("response") if e else None
        data = resp.get("data") if isinstance(resp, dict) else None
        if keep and isinstance(data, dict): data = pick(data, keep)
        req = e.get("request") if e else None
        body = ""
        if req is not None: body += '<div class="ex-title">Request</div>' + short(req, 12)
        if data is not None: body += f'<div class="ex-title">Response {e["status"]} — data</div>' + short(data, 14)
        elif e: body += f'<div class="ex-title">Response</div><pre class="json">{e["status"]} {esc(e.get("statusText") or "")}</pre>'
        rows.append(f'<div class="step"><div class="step-n">{i}</div><div class="step-b"><div class="step-t">{esc(title)}</div>'
                    f'<div><span class="verb sm {o["verb"].lower()}">{o["verb"]}</span> <code>{esc(o["path"])}</code> · {esc(o["access"])}'
                    f'{" · Idempotency-Key" if o["idempotent"] else ""}</div><p class="effect">{effect(o)}</p>{body}</div></div>')
    return "\n".join(rows)

# ------------------------------------------------------------------ diagram
TREE_SVG = """
<svg viewBox="0 0 760 470" class="diagram" xmlns="http://www.w3.org/2000/svg" font-family="Segoe UI, Arial" font-size="11">
 <defs><marker id="m" markerWidth="8" markerHeight="8" refX="7" refY="4" orient="auto"><path d="M0,0 L8,4 L0,8 z" fill="#475569"/></marker></defs>
 <rect x="300" y="8" width="160" height="44" rx="8" fill="#0b3b60"/><text x="380" y="28" text-anchor="middle" fill="#fff" font-weight="700" font-size="13">Client</text><text x="380" y="44" text-anchor="middle" fill="#cbd5e1">/clients</text>
 <rect x="300" y="88" width="160" height="44" rx="8" fill="#0e5a8a"/><text x="380" y="108" text-anchor="middle" fill="#fff" font-weight="700" font-size="13">Project (1..n)</text><text x="380" y="124" text-anchor="middle" fill="#cbd5e1">/clients/{id}/projects · /projects</text>
 <line x1="380" y1="52" x2="380" y2="85" stroke="#475569" marker-end="url(#m)"/>
 <g fill="#e0f2fe" stroke="#0369a1">
  <rect x="10" y="170" width="140" height="40" rx="6"/><rect x="160" y="170" width="140" height="40" rx="6"/><rect x="310" y="170" width="140" height="40" rx="6"/>
  <rect x="460" y="170" width="140" height="40" rx="6"/><rect x="610" y="170" width="140" height="40" rx="6"/>
 </g>
 <text x="80" y="187" text-anchor="middle" font-weight="600">Plans / attachments</text><text x="80" y="201" text-anchor="middle">/projects/{id}/attachments</text>
 <text x="230" y="187" text-anchor="middle" font-weight="600">Team assignments</text><text x="230" y="201" text-anchor="middle">/projects/{id}/assignments</text>
 <text x="380" y="187" text-anchor="middle" font-weight="600">Quotations (versions)</text><text x="380" y="201" text-anchor="middle">/quotations · phases · lines</text>
 <text x="530" y="187" text-anchor="middle" font-weight="600">Client advances</text><text x="530" y="201" text-anchor="middle">/projects/{id}/advances</text>
 <text x="680" y="187" text-anchor="middle" font-weight="600">Settlements</text><text x="680" y="201" text-anchor="middle">/settlements · certificate</text>
 <g stroke="#475569" marker-end="url(#m)"><line x1="330" y1="132" x2="80" y2="167"/><line x1="350" y1="132" x2="230" y2="167"/><line x1="380" y1="132" x2="380" y2="167"/><line x1="410" y1="132" x2="530" y2="167"/><line x1="430" y1="132" x2="680" y2="167"/></g>
 <rect x="230" y="250" width="300" height="44" rx="8" fill="#fef3c7" stroke="#b45309"/><text x="380" y="270" text-anchor="middle" font-weight="700" font-size="12">Project ledger (append-only)</text><text x="380" y="286" text-anchor="middle">/projects/{id}/ledger · credits − debits = position</text>
 <g stroke="#b45309" marker-end="url(#m)"><line x1="380" y1="210" x2="380" y2="247"/><line x1="530" y1="210" x2="470" y2="247"/></g>
 <text x="365" y="234" text-anchor="end" font-size="10" fill="#92400e">credit: approved quotations, variations, advances, returns</text>
 <g fill="#dcfce7" stroke="#15803d">
  <rect x="10" y="340" width="140" height="44" rx="6"/><rect x="160" y="340" width="140" height="44" rx="6"/><rect x="310" y="340" width="140" height="44" rx="6"/>
  <rect x="460" y="340" width="140" height="44" rx="6"/><rect x="610" y="340" width="140" height="44" rx="6"/>
 </g>
 <text x="80" y="358" text-anchor="middle" font-weight="600">Material bills</text><text x="80" y="373" text-anchor="middle">+ captures, returns</text>
 <text x="230" y="358" text-anchor="middle" font-weight="600">Attendance → payroll</text><text x="230" y="373" text-anchor="middle">labour allocation</text>
 <text x="380" y="358" text-anchor="middle" font-weight="600">Vehicle transactions</text><text x="380" y="373" text-anchor="middle">costs with projectId</text>
 <text x="530" y="358" text-anchor="middle" font-weight="600">Site expenses</text><text x="530" y="373" text-anchor="middle">/assets-and-expenses</text>
 <text x="680" y="358" text-anchor="middle" font-weight="600">Vendor payments / cash</text><text x="680" y="373" text-anchor="middle">tagged with projectId</text>
 <g stroke="#15803d" marker-end="url(#m)"><line x1="80" y1="340" x2="290" y2="297"/><line x1="230" y1="340" x2="330" y2="297"/><line x1="380" y1="340" x2="380" y2="297"/><line x1="530" y1="340" x2="430" y2="297"/></g>
 <line x1="680" y1="340" x2="520" y2="297" stroke="#94a3b8" stroke-dasharray="4"/>
 <text x="380" y="401" text-anchor="middle" font-size="10" fill="#166534">debit (arrows above): material cost, labour, vehicle cost, site expenses</text>
 <rect x="160" y="415" width="440" height="44" rx="8" fill="#ede9fe" stroke="#6d28d9"/><text x="380" y="435" text-anchor="middle" font-weight="700" font-size="12">Reports · exports · shares · audit</text><text x="380" y="451" text-anchor="middle">project statement · P&amp;L by project · PDF/XLSX/CSV · share links</text>
 <line x1="380" y1="294" x2="380" y2="412" stroke="#6d28d9" stroke-dasharray="3" marker-end="url(#m)"/>
</svg>"""

# ------------------------------------------------------------------ sections
lv_rows = "".join(f'<tr><td><b>{lv}</b></td><td>{esc(t)}</td><td>{counts[lv]}</td><td>{esc(d)}</td></tr>' for lv, t, d in LEVELS)
client_req = B.field_table(B.schemas["ClientRequest"], "ClientRequest (create / update body)", {"ClientRequest"}) if "ClientRequest" in B.schemas else ""
client_dto = (ex("GET /api/v1/clients/{clientId}") or {}).get("response", {}).get("data", {})
dto_rows = "".join(f"<tr><td><code>{esc(k)}</code></td><td>{esc(json.dumps(v, ensure_ascii=False))}</td></tr>" for k, v in client_dto.items())
list_q = [p for p in B.openapi["paths"]["/api/v1/clients"]["get"].get("parameters", [])]
q_rows = "".join(f"<tr><td><code>{esc(p['name'][0].lower() + p['name'][1:])}</code></td><td>{esc(B.type_of(p.get('schema', {}))[0])}</td></tr>" for p in list_q)

overview = f"""
<h2 id="c1" class="newpage">1. Overview</h2>
<p>A <b>client</b> is the customer the business builds for. Everything financial in WorkLedger hangs off a client through its
<b>projects</b>: quotations are priced per project, advances are received per project, costs (materials, labour, vehicles, site
expenses) are charged to a project, and the final settlement closes a project. This document covers the Clients API, its sub-APIs,
and every other API that is connected to a client, which is {len(connected)} of the API's {len(ops)} operations.</p>
{TREE_SVG}
<h3>1.1 Connection levels</h3>
<table><thead><tr><th>Level</th><th>Group</th><th>Operations</th><th>What it covers</th></tr></thead><tbody>{lv_rows}</tbody></table>
<p class="muted">Classification is derived from the code: routes under <code>/clients</code>, <code>/projects</code>, <code>/quotations</code>,
<code>/settlements</code>; any operation whose request body or query accepts <code>projectId</code> or <code>clientId</code>;
every operation on a record that stores a projectId (bills, captures, attendance, vehicle transactions, expenses, vendor payments);
and payroll, which allocates labour to projects through attendance.
The {len(not_connected)} operations not covered here (auth, business settings, vendor/employee/vehicle master data, payroll deductions,
cash accounts and similar) do not reference a client or project.</p>
<h3>1.2 Key rules</h3>
<ul>
<li><b>Base URL</b> <code>http://localhost:5020/api/v1</code> (development). Every call needs <code>Authorization: Bearer &lt;accessToken&gt;</code>.</li>
<li><b>Tenant isolation</b>: clients belong to the business in the token. Clients of another business return 404.</li>
<li><b>Visibility</b>: Owners and Administrators see all clients. Site Supervisors and Viewers see only clients that have at least one project assigned to them, and only those projects; anything else returns 404.</li>
<li><b>Delete = archive when there is history</b>: <code>DELETE /clients/{{id}}</code> physically deletes a client without projects and archives one with projects (<code>{{"deleted": false, "archived": true}}</code>). Archived clients are hidden from lists unless <code>includeArchived=true</code>, and cannot be edited (409 <code>INVALID_STATE</code>).</li>
<li><b>Closed projects</b>: after a settlement is finalized, postings to that project return 409 <code>PROJECT_CLOSED</code> until the Owner reopens it.</li>
<li>Responses use <code>{{"data", "meta"}}</code>; errors use <code>{{"error": {{"code", "message", "fields", "traceId"}}}}</code>.</li>
</ul>"""

model = f"""
<h2 id="c2" class="newpage">2. Client resource</h2>
<h3>2.1 Request fields</h3>{client_req}
<p>Validation: <code>name</code> is required (max 200); <code>email</code> must be a valid address when given. Errors come back as 400 <code>VALIDATION_ERROR</code> with per-field messages.</p>
<h3>2.2 Response (ClientDto)</h3>
<table><thead><tr><th>Field</th><th>Example value</th></tr></thead><tbody>{dto_rows}</tbody></table>
<p><code>projectCount</code> counts the client's non-archived projects.</p>
<h3>2.3 List query (<code>GET /clients</code>)</h3>
<table><thead><tr><th>Parameter</th><th>Type</th></tr></thead><tbody>{q_rows}</tbody></table>
<p><code>search</code> matches name, place or phone. Results are ordered by name and paged (<code>meta.page</code>, <code>pageSize</code>, <code>totalCount</code>, <code>totalPages</code>).</p>
<h3>2.4 Project fields created under a client</h3>
<p><code>POST /clients/{{clientId}}/projects</code> creates a project already linked to the client (the <code>clientId</code> comes from the route). <code>totalSqft</code> is calculated as ground floor + first floor unless <code>totalSqftOverride</code> is sent. Project responses carry <code>clientId</code> and <code>clientName</code>, so a client screen can be built from project data alone.</p>
{B.field_table(B.schemas["ProjectRequest"], "ProjectRequest", {"ProjectRequest"}) if "ProjectRequest" in B.schemas else ""}
<h3>2.5 Audit</h3>
<p>Client changes are audited (<code>client.created</code>, <code>client.archived</code>, <code>client.deleted</code>, and <code>project.*</code> for its projects). Read them with <code>GET /audit?entityType=Client&amp;entityId={{clientId}}</code> or <code>?action=project.</code>.</p>"""

journey = f"""
<h2 id="c3" class="newpage">3. End-to-end flow for one client</h2>
<p>The order a client app normally follows, from creating the client to archiving it. Each step shows the API, who may call it, what it does to the client's project, and the request/response captured from the API running against the demo database (ids are real, tokens masked).</p>
{journey_html()}"""

eff_rows = "".join(f'<tr><td><span class="verb sm {o["verb"].lower()}">{o["verb"]}</span></td><td><code>{esc(o["path"].replace("/api/v1", "", 1))}</code></td><td>{effect(o)}</td></tr>'
                   for o in connected if o["verb"] != "GET")
effects = f"""
<h2 id="c4" class="newpage">4. How each connected API affects the client's project</h2>
<p>The project ledger is the client's running position: <b>credits</b> (approved quotations and variations, advances, returns) minus <b>debits</b> (materials, labour, vehicle costs, site expenses). Entries are append-only: corrections and voids add reversal entries. Every write below that moves money accepts an <code>Idempotency-Key</code>.</p>
<table><thead><tr><th>Method</th><th>Path</th><th>Effect on the client / project</th></tr></thead><tbody>{eff_rows}</tbody></table>
<h3>4.1 Settlement maths</h3>
<p>Settlement compares the approved contract value (approved quotations + variations) with the costs charged to the project (material net, labour, site and vehicle costs) and with the advances received from the client. The result is a net amount and a direction: <b>Receivable</b> (client owes) or <b>Payable</b> (business owes the client). <code>GET /projects/{{id}}/settlement-preview</code> shows the live figures without saving anything.</p>"""

acc_rows = "".join(f'<tr><td>{o["level"]}</td><td><span class="verb sm {o["verb"].lower()}">{o["verb"]}</span> <code>{esc(o["path"].replace("/api/v1", "", 1))}</code></td>' +
                   "".join(f"<td>{c}</td>" for c in access_cells(o)) + "</tr>" for o in connected)
access = f"""
<h2 id="c5" class="newpage">5. Access matrix</h2>
<p>✔ = allowed · ✔ assigned = only for projects (and their clients) assigned to the user · — = 403 FORBIDDEN. Assign users with <code>POST /projects/{{id}}/assignments</code>.</p>
<table class="matrix"><thead><tr><th>Level</th><th>Operation</th><th>Owner</th><th>Admin</th><th>Site Supervisor</th><th>Viewer</th></tr></thead><tbody>{acc_rows}</tbody></table>"""

SCREENS = [
    ("Client list", ["GET /api/v1/clients"]),
    ("Add / edit client", ["POST /api/v1/clients", "PUT /api/v1/clients/{clientId}"]),
    ("Client detail: summary + projects tab", ["GET /api/v1/clients/{clientId}", "GET /api/v1/clients/{clientId}/projects"]),
    ("New project for client", ["POST /api/v1/clients/{clientId}/projects"]),
    ("Project overview (balance, plans, team)", ["GET /api/v1/projects/{projectId}", "GET /api/v1/projects/{projectId}/attachments", "GET /api/v1/projects/{projectId}/assignments"]),
    ("Quotations tab", ["GET /api/v1/projects/{projectId}/quotations", "GET /api/v1/quotation-templates", "GET /api/v1/quotations/{quotationId}/pdf"]),
    ("Payments-from-client tab", ["GET /api/v1/projects/{projectId}/advances", "POST /api/v1/projects/{projectId}/advances"]),
    ("Costs tab", ["GET /api/v1/material-bills", "GET /api/v1/assets-and-expenses", "GET /api/v1/vehicles/{vehicleId}/transactions"]),
    ("Ledger / statement tab", ["GET /api/v1/projects/{projectId}/ledger", "GET /api/v1/reports/projects/{projectId}/statement", "POST /api/v1/exports"]),
    ("Settlement tab", ["GET /api/v1/projects/{projectId}/settlement-preview", "POST /api/v1/projects/{projectId}/settlements", "POST /api/v1/settlements/{settlementId}/finalize", "GET /api/v1/settlements/{settlementId}/pdf"]),
    ("Share with the client", ["POST /api/v1/shares", "DELETE /api/v1/shares/{shareId}"]),
]
for _, keys in SCREENS:
    for k in keys: assert k in by_key, k
scr_rows = "".join(f"<tr><td>{esc(s)}</td><td>" + "<br>".join(f'<span class="verb sm {k.split()[0].lower()}">{k.split()[0]}</span> <code>{esc(k.split()[1].replace("/api/v1", "", 1))}</code>' for k in keys) + "</td></tr>" for s, keys in SCREENS)
screens = f"""
<h2 id="c6" class="newpage">6. Client app screens → APIs</h2>
<p>A suggested mapping for a Flutter or web client-management module. Filters: material bills and expenses take <code>?projectId=</code>; reports take <code>from</code>/<code>to</code> plus <code>projectId</code>; exports take <code>reportType=ProjectStatement</code> with <code>projectId</code>.</p>
<table><thead><tr><th>Screen</th><th>APIs</th></tr></thead><tbody>{scr_rows}</tbody></table>
<h3>6.1 Example: load a client with its projects and balances</h3>
<pre class="code dart">{esc('''final client   = (await api.dio.get('/clients/$clientId')).data['data'];
final projects = (await api.dio.get('/clients/$clientId/projects')).data['data'] as List;
final details  = await Future.wait(projects.map((p) => api.dio.get('/projects/${p['id']}')));
final balances = details.map((r) => r.data['data']['balance']).toList();   // credits, debits, balance, approvedContractValue, advancesReceived''')}</pre>"""

# endpoint reference by level
ref = ['<h2 id="c7" class="newpage">7. Endpoint reference</h2>',
       "<p>Every operation connected to a client, grouped by connection level, with parameters, request fields, a captured example and response codes.</p>"]
toc_lv = []
for i, (lv, title, desc) in enumerate(LEVELS, 1):
    group = [o for o in connected if o["level"] == lv]
    if not group: continue
    ref.append(f'<h3 id="lv-{lv}" class="newpage-soft">7.{i} {lv} — {esc(title)} <span class="muted">({len(group)})</span></h3><p>{esc(desc)}</p>')
    toc_lv.append(f'<li><a href="#lv-{lv}">7.{i} {lv} — {esc(title)}</a></li>')
    if lv == "L4":
        ref.append("<p>The <b>Linked by</b> column shows how each operation reaches a client's project: a <code>projectId</code>/<code>clientId</code> in its body or query, the projectId stored on the record it acts on, or payroll's labour allocation.</p>")
    link_col = lv == "L4"
    ref.append('<table class="summary"><thead><tr><th>Method</th><th>Path</th><th>Access</th>' + ("<th>Linked by</th>" if link_col else "") + '</tr></thead><tbody>' +
               "".join(f'<tr><td><span class="verb sm {o["verb"].lower()}">{o["verb"]}</span></td><td><code>{esc(o["path"].replace("/api/v1", "", 1))}</code></td><td>{esc(o["access"])}</td>' +
                       (f'<td>{esc(o["link"])}</td>' if link_col else "") + "</tr>" for o in group) + "</tbody></table>")
    for o in group: ref.append(B.endpoint_card(o))

nc_rows = "".join(f'<tr><td><span class="verb sm {o["verb"].lower()}">{o["verb"]}</span> <code>{esc(o["path"].replace("/api/v1", "", 1))}</code></td></tr>' for o in not_connected)
appendix = f"""<h2 id="c8" class="newpage">8. Appendix: operations not connected to a client</h2>
<p>For completeness: these {len(not_connected)} operations neither live under a client/project route nor accept a projectId or clientId. They are documented in the full API documentation (<code>WorkLedger-API-Documentation.pdf</code>).</p>
<table class="summary"><tbody>{nc_rows}</tbody></table>"""

toc = f"""<div class="toc newpage"><h2>Contents</h2><ol class="toc-list">
<li><a href="#c1">1. Overview</a></li><li><a href="#c2">2. Client resource</a></li><li><a href="#c3">3. End-to-end flow for one client</a></li>
<li><a href="#c4">4. How each connected API affects the client's project</a></li><li><a href="#c5">5. Access matrix</a></li>
<li><a href="#c6">6. Client app screens → APIs</a></li><li><a href="#c7">7. Endpoint reference</a><ol>{''.join(toc_lv)}</ol></li>
<li><a href="#c8">8. Appendix: operations not connected to a client</a></li></ol></div>"""

cover = f"""<div class="cover"><div class="brand">HEAVEN ARCHITECTURE · WORKLEDGER</div>
<h1>Clients API</h1><div class="subtitle">Client APIs, sub-APIs and every connected API</div>
<table class="cover-meta"><tbody>
<tr><td>Client APIs (L0)</td><td>{counts['L0']}</td></tr><tr><td>Client sub-APIs (L1)</td><td>{counts['L1']}</td></tr>
<tr><td>Project APIs + documents (L2–L3)</td><td>{counts['L2'] + counts['L3']}</td></tr>
<tr><td>Connected + supporting APIs (L4–L5)</td><td>{counts['L4'] + counts['L5']}</td></tr>
<tr><td>Total connected operations</td><td>{len(connected)} of {len(ops)}</td></tr>
<tr><td>Base URL</td><td><code>http://localhost:5020/api/v1</code></td></tr><tr><td>Generated</td><td>{B.today}</td></tr>
</tbody></table><p class="cover-note">Derived from the controllers, the OpenAPI specification and a verified Postman run against the demo database. No credentials included.</p></div>"""

CSS = B.CSS.replace('"WorkLedger Operations API v1"', '"WorkLedger Clients API · connected APIs"') + """
.step { display: flex; gap: 10px; border-left: 3px solid #0e5a8a; padding: 4px 0 8px 10px; margin: 8px 0; break-inside: avoid; }
.step-n { flex: 0 0 24px; height: 24px; border-radius: 12px; background: #0e5a8a; color: #fff; text-align: center; line-height: 24px; font-weight: 700; }
.step-b { flex: 1; min-width: 0; } .step-t { font-weight: 700; color: #0b3b60; font-size: 10.5pt; }
.effect { margin: 3px 0; color: #334155; } .step pre.json { font-size: 7.4pt; }
table.matrix { font-size: 7.6pt; } table.matrix td:nth-child(n+3) { text-align: center; white-space: nowrap; }
.newpage-soft { margin-top: 22px; }
"""
page = f"""<!doctype html><html lang="en"><head><meta charset="utf-8"><title>WorkLedger Clients API</title><style>{CSS}</style></head><body>
{cover}{toc}{overview}{model}{journey}{effects}{access}{screens}{''.join(ref)}{appendix}</body></html>"""

assert counts["L0"] >= 5 and counts["L1"] == 2, counts
B.render(page, OUT_PDF)
print("levels:", counts, "connected:", len(connected), "not connected:", len(not_connected))
