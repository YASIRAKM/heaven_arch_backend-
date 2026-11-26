"""Generates the WorkLedger Operations Postman collection (v2.1) + environment.
Requests run top-to-bottom against a seeded database (owner@heavenarchitecture.local / Owner@12345)
and save created ids into collection variables."""
import json, sys, uuid

# Usage (from the repo root): python docs/postman/build_postman.py docs/postman
OUT_DIR = sys.argv[1] if len(sys.argv) > 1 else "."
folders = []
cur = None

def folder(name, description):
    global cur
    cur = {"name": name, "description": description, "item": []}
    folders.append(cur)

def js_status(codes):
    codes = codes if isinstance(codes, list) else [codes]
    return [f"pm.test('status {'/'.join(map(str, codes))}', () => pm.expect(pm.response.code).to.be.oneOf({json.dumps(codes)}));"]

def req(name, method, path, body=None, *, status=200, save=None, tests=None, form=None, auth=True, headers=None, desc=None, prerequest=None, raw_url=None):
    url = raw_url or "{{baseUrl}}" + path
    exec_ = js_status(status)
    if save or tests:
        exec_.append("let json = {}; try { json = pm.response.json(); } catch (e) {}")
    for var, expr in (save or {}).items():
        exec_.append(f"try {{ const v = {expr}; if (v !== undefined && v !== null) pm.collectionVariables.set('{var}', v); }} catch (e) {{}}")
    exec_ += tests or []
    item = {"name": name, "event": [{"listen": "test", "script": {"type": "text/javascript", "exec": exec_}}],
            "request": {"method": method, "header": [], "url": url}}
    if prerequest:
        item["event"].insert(0, {"listen": "prerequest", "script": {"type": "text/javascript", "exec": prerequest}})
    if desc: item["request"]["description"] = desc
    if not auth: item["request"]["auth"] = {"type": "noauth"}
    for k, v in (headers or {}).items():
        item["request"]["header"].append({"key": k, "value": v})
    if body is not None:
        item["request"]["header"].append({"key": "Content-Type", "value": "application/json"})
        item["request"]["body"] = {"mode": "raw", "raw": json.dumps(body, indent=2), "options": {"raw": {"language": "json"}}}
    if form is not None:
        item["request"]["body"] = {"mode": "formdata", "formdata": form}
    cur["item"].append(item)

def idem(): return {"Idempotency-Key": "{{$guid}}"}
def ftext(k, v): return {"key": k, "value": v, "type": "text"}
def ffile(k, src): return {"key": k, "type": "file", "src": src}

D = "json.data"

# ---------------------------------------------------------------- 0 health
folder("00 Health", "Unauthenticated liveness and readiness probes.")
req("Liveness", "GET", "", auth=False, raw_url="{{baseUrl}}/health/live")
req("Readiness (database)", "GET", "", auth=False, raw_url="{{baseUrl}}/health/ready", tests=["pm.test('healthy', () => pm.expect(pm.response.json().status).to.eql('Healthy'));"])

# ---------------------------------------------------------------- 1 auth
folder("01 Auth", "Email/password, rotating refresh tokens, Google OAuth (disabled until configured), password reset.")
req("Login (seeded owner)", "POST", "/api/v1/auth/login", {"email": "{{ownerEmail}}", "password": "{{ownerPassword}}", "businessId": None, "deviceId": "postman"},
    auth=False, save={"accessToken": f"{D}.accessToken", "refreshToken": f"{D}.refreshToken", "userId": f"{D}.user.id", "businessId": f"{D}.user.businessId"},
    desc="Stores accessToken/refreshToken. All other requests use the collection's Bearer auth.")
req("Me", "GET", "/api/v1/auth/me")
req("Refresh (rotate)", "POST", "/api/v1/auth/refresh", {"refreshToken": "{{refreshToken}}"}, auth=False,
    save={"accessToken": f"{D}.accessToken", "refreshToken": f"{D}.refreshToken"}, desc="Old refresh token is revoked; reusing it revokes the whole family.")
req("Switch business", "POST", "/api/v1/auth/switch-business", {"businessId": "{{businessId}}"}, save={"accessToken": f"{D}.accessToken", "refreshToken": f"{D}.refreshToken"})
req("Register new business (separate tenant)", "POST", "/api/v1/auth/register",
    {"businessName": "Postman Test Co {{$timestamp}}", "fullName": "Postman Owner", "email": "postman+{{$timestamp}}@test.local", "password": "Passw0rd!123", "phone": None, "currency": "INR", "timeZoneId": "Asia/Kolkata"},
    auth=False, status=201, save={"otherTenantToken": f"{D}.accessToken"})
req("Forgot password", "POST", "/api/v1/auth/forgot-password", {"email": "{{ownerEmail}}"}, auth=False, status=202)
req("Reset password (invalid code → 400)", "POST", "/api/v1/auth/reset-password", {"email": "{{ownerEmail}}", "token": "not-a-real-code", "newPassword": "NewPassw0rd!"}, auth=False, status=400)
req("Change password (wrong current → 400)", "POST", "/api/v1/auth/change-password", {"currentPassword": "wrong", "newPassword": "Whatever123!"}, status=400)
req("Google sign-in start", "GET", "/api/v1/auth/google/start?returnUrl=", auth=False, status=[302, 400],
    desc="Browser flow. Returns 400 GOOGLE_NOT_CONFIGURED until Authentication:Google:ClientId/ClientSecret are set; then 302 to Google. Google redirects to /api/v1/auth/google/callback (handled by middleware) and then /complete.")
req("Google sign-in complete", "GET", "/api/v1/auth/google/complete", auth=False, status=[400, 401],
    desc="Called by the browser after Google's callback; exchanges the Google identity for WorkLedger tokens. Without a Google session it returns 400/401.")

# ---------------------------------------------------------------- 2 business
folder("02 Business & members", "Settings (payroll policy, numbering), members and roles. Owner only, except member listing.")
req("Get business settings", "GET", "/api/v1/business")
req("Update business settings", "PUT", "/api/v1/business", {"name": "Heaven Architecture", "currency": "INR", "timeZoneId": "Asia/Kolkata", "address": "Bengaluru", "phone": None,
    "email": "owner@heavenarchitecture.local", "weekStartsOn": "Monday", "halfDayUnits": 0.5, "leaveUnits": 0, "monthlyToDailyDivisor": 26, "quotationNumberPrefix": "QT", "settlementNumberPrefix": "ST"})
req("List members", "GET", "/api/v1/business/members")
req("Add member (Site Supervisor)", "POST", "/api/v1/business/members", {"email": "supervisor+{{$timestamp}}@test.local", "fullName": "Postman Supervisor", "phone": None, "password": "Member@12345", "role": "SiteSupervisor"},
    status=201, save={"memberUserId": f"{D}.userId"})
req("Update member role", "PUT", "/api/v1/business/members/{{memberUserId}}", {"role": "SiteSupervisor", "isActive": True})

# ---------------------------------------------------------------- 3 clients
folder("03 Clients", "Clients own projects. Delete archives a client with history.")
req("Create client", "POST", "/api/v1/clients", {"name": "Mr. Rahul Sharma", "place": "Whitefield, Bengaluru", "phone": "9880011223", "email": "rahul.sharma@example.com", "notes": "Postman run {{$timestamp}}"},
    status=201, save={"clientId": f"{D}.id"})
req("List clients", "GET", "/api/v1/clients?search=Sharma&page=1&pageSize=25")
req("Get client", "GET", "/api/v1/clients/{{clientId}}")
req("Update client", "PUT", "/api/v1/clients/{{clientId}}", {"name": "Mr. Rahul Sharma", "place": "Whitefield, Bengaluru", "phone": "9880011223", "email": "rahul.sharma@example.com", "notes": "Updated by Postman"})
req("Create project for client", "POST", "/api/v1/clients/{{clientId}}/projects",
    {"name": "Villa - Whitefield {{$timestamp}}", "category": "NewBuilding", "siteAddress": "Plot 42, Palm Meadows", "place": "Whitefield", "groundFloorSqft": 1250.5, "firstFloorSqft": 980.25,
     "totalSqftOverride": None, "designerName": "Ar. Meera Iyer", "contractorName": "Heaven Architecture", "status": "Active", "startDate": "2026-10-01", "endDate": None, "notes": None},
    status=201, save={"projectId": f"{D}.id"}, tests=["pm.test('area = GF + FF', () => pm.expect(json.data.totalSqft).to.eql(2230.75));"])
req("List client projects", "GET", "/api/v1/clients/{{clientId}}/projects")

# ---------------------------------------------------------------- 4 projects
folder("04 Projects", "Projects, plan attachments (multipart), assignments for Site Supervisors / Viewers.")
req("List projects", "GET", "/api/v1/projects?status=Active&page=1&pageSize=25")
req("Get project", "GET", "/api/v1/projects/{{projectId}}")
req("Update project", "PUT", "/api/v1/projects/{{projectId}}",
    {"name": "Villa - Whitefield (Postman)", "category": "NewBuilding", "siteAddress": "Plot 42, Palm Meadows", "place": "Whitefield", "groundFloorSqft": 1250.5, "firstFloorSqft": 980.25,
     "totalSqftOverride": None, "designerName": "Ar. Meera Iyer", "contractorName": "Heaven Architecture", "status": "Active", "startDate": "2026-10-01", "endDate": None, "notes": "Updated"})
req("Upload plans (multipart)", "POST", "/api/v1/projects/{{projectId}}/attachments", status=201,
    form=[ffile("files", "samples/plan.pdf"), ffile("files", "samples/receipt.png"), ftext("type", "GroundFloor"), ftext("title", "Ground floor plan")],
    save={"fileId": f"{D}[0].file.id", "fileUrl": f"{D}[0].file.url"}, desc="Field 'files' may repeat. Images and PDFs; signature, size, page count and active content are validated.")
req("List project attachments", "GET", "/api/v1/projects/{{projectId}}/attachments")
req("Assign member to project", "POST", "/api/v1/projects/{{projectId}}/assignments", {"userId": "{{memberUserId}}"}, status=201)
req("List project assignments", "GET", "/api/v1/projects/{{projectId}}/assignments")
req("Remove assignment", "DELETE", "/api/v1/projects/{{projectId}}/assignments/{{memberUserId}}", status=204)

# ---------------------------------------------------------------- 5 quotations
folder("05 Quotations", "Versioned phase-based quotations. Approval adds one project credit; revisions supersede.")
req("Quotation templates", "GET", "/api/v1/quotation-templates", tests=["pm.test('sample total 6,56,200', () => pm.expect(json.data[0].grandTotal).to.eql(656200));"])
req("Create quotation from template", "POST", "/api/v1/projects/{{projectId}}/quotations",
    {"kind": "Initial", "title": "G+1 residence — construction and design", "quotationDate": "2026-10-02", "validUntil": "2026-11-01", "notes": None, "phases": None, "useDefaultTemplate": True},
    status=201, save={"quotationId": f"{D}.id"},
    tests=["pm.test('labour 2,12,700 + materials/design 4,43,500', () => { pm.expect(json.data.totalLabor).to.eql(212700); pm.expect(json.data.totalMaterialsAndDesign).to.eql(443500); });"])
req("Get quotation", "GET", "/api/v1/quotations/{{quotationId}}")
req("Update draft quotation", "PUT", "/api/v1/quotations/{{quotationId}}",
    {"kind": "Initial", "title": "G+1 residence — construction and design", "quotationDate": "2026-10-02", "validUntil": "2026-11-15", "notes": "Validity extended", "phases": None, "useDefaultTemplate": True})
req("Submit quotation", "POST", "/api/v1/quotations/{{quotationId}}/submit")
req("Approve quotation", "POST", "/api/v1/quotations/{{quotationId}}/approve", {"notes": "Approved by client on call"}, headers=idem(),
    desc="Idempotent; also honours Idempotency-Key. Posts one QuotationApproved credit to the project ledger.")
req("List project quotations", "GET", "/api/v1/projects/{{projectId}}/quotations")
req("Quotation PDF", "GET", "/api/v1/quotations/{{quotationId}}/pdf")
req("Revise approved quotation (new draft version)", "POST", "/api/v1/quotations/{{quotationId}}/revise", status=201, save={"revisionId": f"{D}.id"})
req("Submit revision", "POST", "/api/v1/quotations/{{revisionId}}/submit")
req("Reject revision", "POST", "/api/v1/quotations/{{revisionId}}/reject", {"reason": "Client keeps the original scope"})
variation_phases = [{"name": "Compound wall", "kind": "Construction", "sortOrder": 1, "lines": [{"itemNo": "1.1", "description": "Compound wall with gate pillars", "laborAmount": 18000, "materialAmount": 32000, "sortOrder": 1}]}]
req("Create additional quotation (variation)", "POST", "/api/v1/projects/{{projectId}}/quotations",
    {"kind": "Additional", "title": "Compound wall variation", "quotationDate": "2026-10-20", "validUntil": None, "notes": None, "phases": variation_phases, "useDefaultTemplate": False},
    status=201, save={"variationId": f"{D}.id"})
req("Submit variation", "POST", "/api/v1/quotations/{{variationId}}/submit")
req("Approve variation", "POST", "/api/v1/quotations/{{variationId}}/approve", {"notes": None}, headers=idem())

# ---------------------------------------------------------------- 6 project ledger
folder("06 Project ledger & advances", "Client advances credit the project and the cashbook separately.")
req("Record client advance", "POST", "/api/v1/projects/{{projectId}}/advances", {"receivedDate": "2026-10-05", "amount": 200000, "mode": "Bank", "cashAccountId": None, "reference": "RTGS-{{$timestamp}}", "notes": "First advance"},
    status=201, headers=idem())
req("List advances", "GET", "/api/v1/projects/{{projectId}}/advances")
req("Project ledger", "GET", "/api/v1/projects/{{projectId}}/ledger?from=2026-10-01&to=2026-12-31",
    tests=["pm.test('credits include quotation + variation + advance', () => pm.expect(json.data.credits).to.eql(906200));"])

# ---------------------------------------------------------------- 7 cashbook
folder("07 Cash accounts & cashbook", "Actual cash/bank movements. Closing = opening + inflows − outflows.")
req("List cash accounts", "GET", "/api/v1/cash-accounts",
    save={"cashAccountId": "json.data.find(a => a.type === 'Cash').id", "bankAccountId": "json.data.find(a => a.type === 'Bank').id"})
req("Create account", "POST", "/api/v1/cash-accounts", {"name": "Petty cash {{$timestamp}}", "type": "Cash", "openingBalance": 2000, "openingDate": "2026-10-01", "isDefault": False, "isActive": True},
    status=201, save={"pettyAccountId": f"{D}.id"})
req("Update account", "PUT", "/api/v1/cash-accounts/{{pettyAccountId}}", {"name": "Petty cash {{$timestamp}}", "type": "Cash", "openingBalance": 2500, "openingDate": "2026-10-01", "isDefault": False, "isActive": True})
req("Manual cashbook entry", "POST", "/api/v1/cashbook/entries", {"accountId": "{{bankAccountId}}", "entryDate": "2026-10-31", "direction": "Outflow", "amount": 118, "description": "Bank charges", "projectId": None},
    status=201, headers=idem())
req("Transfer between accounts", "POST", "/api/v1/cashbook/transfers", {"fromAccountId": "{{bankAccountId}}", "toAccountId": "{{cashAccountId}}", "transferDate": "2026-10-06", "amount": 25000, "description": None},
    status=201, headers=idem(), save={"cashEntryId": f"{D}[0].id"})
req("Reconcile entries", "POST", "/api/v1/cashbook/reconcile", {"entryIds": ["{{cashEntryId}}"], "reconciled": True})
req("Cashbook", "GET", "/api/v1/cashbook?from=2026-10-01&to=2026-12-31")

# ---------------------------------------------------------------- 8 vendors
folder("08 Vendors", "Vendor ledger: credit = owed (opening, bills), debit = paid/returned.")
req("Create vendor", "POST", "/api/v1/vendors", {"name": "Bright Electricals {{$timestamp}}", "contactPerson": "Anil", "phone": "9886012345", "email": None, "category": "Electrical", "address": "KR Puram",
    "gstin": None, "openingBalance": 5000, "openingBalanceDate": "2026-09-30", "notes": None}, status=201, save={"vendorId": f"{D}.id"})
req("List vendors", "GET", "/api/v1/vendors?search=Bright&page=1&pageSize=25")
req("Get vendor", "GET", "/api/v1/vendors/{{vendorId}}")
req("Update vendor", "PUT", "/api/v1/vendors/{{vendorId}}", {"name": "Bright Electricals {{$timestamp}}", "contactPerson": "Anil Kumar", "phone": "9886012345", "email": None, "category": "Electrical",
    "address": "KR Puram, Bengaluru", "gstin": None, "openingBalance": 5000, "openingBalanceDate": "2026-09-30", "notes": None})

# ---------------------------------------------------------------- 9 material bills
folder("09 Material bills", "Draft → review → post (confirm total) → returns / void. net = gross + charges − returns + adjustment + rounding.")
wiring = {"projectId": "{{projectId}}", "vendorId": "{{vendorId}}", "billNumber": "W-{{$timestamp}}", "billDate": "2026-10-12", "category": "Electrical", "siteReference": None,
          "freight": 0, "loading": 0, "otherCharges": 0, "otherAdjustment": 0, "rounding": -0.5, "notes": None,
          "lines": [{"itemName": "2.5 sq mm FR wire", "quantity": 2, "unit": "ROL", "rate": 2450, "isReturn": False, "sortOrder": 1},
                    {"itemName": "PVC insulation tape", "quantity": 10, "unit": "NOS", "rate": 49.85, "isReturn": False, "sortOrder": 2},
                    {"itemName": "Sample switch (free)", "quantity": 1, "unit": "NOS", "rate": 0, "isReturn": False, "sortOrder": 3}]}
req("Create bill (wiring, rounding −0.50)", "POST", "/api/v1/material-bills", wiring, status=201, save={"billId": f"{D}.id"},
    tests=["pm.test('5,398.50 rounds to 5,398.00', () => { pm.expect(json.data.grossAmount).to.eql(5398.5); pm.expect(json.data.netAmount).to.eql(5398); });"])
req("List bills", "GET", "/api/v1/material-bills?projectId={{projectId}}&status=Draft")
req("Get bill", "GET", "/api/v1/material-bills/{{billId}}")
req("Update draft bill", "PUT", "/api/v1/material-bills/{{billId}}", dict(wiring, notes="Checked against delivery challan"))
req("Review bill", "POST", "/api/v1/material-bills/{{billId}}/review")
req("Post bill (confirm total)", "POST", "/api/v1/material-bills/{{billId}}/post", {"confirmedNetAmount": 5398.0}, headers=idem(),
    desc="confirmedNetAmount must equal the calculated net. Creates a vendor liability and a project material cost.")
req("Record return", "POST", "/api/v1/material-bills/{{billId}}/returns", {"returnDate": "2026-10-14", "reason": "Excess tape", "lines": [{"itemName": "PVC insulation tape", "quantity": 2, "unit": "NOS", "rate": 49.85}]},
    status=201, headers=idem())
req("Attach bill photo (multipart)", "POST", "/api/v1/material-bills/{{billId}}/attachments", form=[ffile("files", "samples/receipt.png")])
cement = {"projectId": "{{projectId}}", "vendorId": "{{vendorId}}", "billNumber": "C-{{$timestamp}}", "billDate": "2026-10-20", "category": "Cement", "siteReference": None,
          "freight": 0, "loading": 115.01, "otherCharges": 0, "otherAdjustment": 0, "rounding": 0, "notes": None,
          "lines": [{"itemName": "OPC 53 grade cement", "quantity": 50, "unit": "BAG", "rate": 498.4736, "isReturn": False, "sortOrder": 1}]}
req("Create second bill (cement 24,923.68 + loading 115.01)", "POST", "/api/v1/material-bills", cement, status=201, save={"bill2Id": f"{D}.id"},
    tests=["pm.test('net 25,038.69', () => pm.expect(json.data.netAmount).to.eql(25038.69));"])
req("Void draft bill", "POST", "/api/v1/material-bills/{{bill2Id}}/void", {"reason": "Entered twice"})
req("Pay vendor", "POST", "/api/v1/vendors/{{vendorId}}/payments", {"paymentDate": "2026-10-15", "amount": 4000, "mode": "Upi", "cashAccountId": "{{bankAccountId}}", "projectId": "{{projectId}}", "reference": "UPI-{{$timestamp}}", "notes": None},
    status=201, headers=idem())
req("Vendor payments", "GET", "/api/v1/vendors/{{vendorId}}/payments")
req("Vendor ledger", "GET", "/api/v1/vendors/{{vendorId}}/ledger?from=2026-09-01&to=2026-12-31",
    tests=["pm.test('payable = 5,000 + 5,398 − 99.70 − 4,000', () => pm.expect(json.data.closingPayable).to.eql(6298.3));"])

# ---------------------------------------------------------------- 10 captures
folder("10 Captures (image / PDF / voice)", "Uploads create review drafts. Nothing is posted until confirm.")
req("Capture bill image", "POST", "/api/v1/captures/images", status=201, form=[ffile("files", "samples/receipt.png"), ftext("target", "MaterialBill"), ftext("projectId", "{{projectId}}"), ftext("vendorId", "{{vendorId}}")],
    save={"captureId": f"{D}.id"}, tests=["pm.test('needs review', () => pm.expect(json.data.state).to.eql('NeedsReview'));"])
req("Get capture", "GET", "/api/v1/captures/{{captureId}}")
req("List captures", "GET", "/api/v1/captures?state=NeedsReview")
req("Review capture (edit draft)", "PUT", "/api/v1/captures/{{captureId}}/review", {"target": None, "fields": {
    "vendorId": "{{vendorId}}", "vendorName": None, "projectId": "{{projectId}}", "billNumber": "IMG-{{$timestamp}}", "date": "2026-10-21", "category": "Cement",
    "freight": 0, "loading": 115.01, "otherCharges": 0, "otherAdjustment": 0, "rounding": 0,
    "lines": [{"itemName": "OPC 53 grade cement", "quantity": 50, "unit": "BAG", "rate": 498.4736, "isReturn": False}],
    "expenseKind": None, "expenseName": None, "amount": None, "notes": None}})
req("Confirm capture → posted bill", "POST", "/api/v1/captures/{{captureId}}/confirm", {"confirmedNetAmount": 25038.69, "cashAccountId": None, "paidFromCashAccount": True},
    tests=["pm.test('confirmed', () => pm.expect(json.data.state).to.eql('Confirmed'));"])
req("Capture voice (transcript)", "POST", "/api/v1/captures/voice", status=201,
    form=[ftext("transcript", "Paid one thousand four hundred fifty for diesel for the site generator today"), ftext("target", "Expense"), ftext("projectId", "{{projectId}}")],
    save={"voiceCaptureId": f"{D}.id"}, desc="Send 'audio' (file) and/or 'transcript' (text).")
req("Review voice capture", "PUT", "/api/v1/captures/{{voiceCaptureId}}/review", {"target": "Expense", "fields": {
    "vendorId": None, "vendorName": None, "projectId": "{{projectId}}", "billNumber": None, "date": "2026-10-22", "category": "Fuel",
    "freight": 0, "loading": 0, "otherCharges": 0, "otherAdjustment": 0, "rounding": 0, "lines": [],
    "expenseKind": "SiteExpense", "expenseName": "Diesel for site generator", "amount": 1450, "notes": None}})
req("Confirm voice capture → site expense", "POST", "/api/v1/captures/{{voiceCaptureId}}/confirm", {"confirmedNetAmount": None, "cashAccountId": "{{cashAccountId}}", "paidFromCashAccount": True})
req("Capture PDF", "POST", "/api/v1/captures/pdfs", status=201, form=[ffile("files", "samples/plan.pdf"), ftext("target", "MaterialBill")], save={"pdfCaptureId": f"{D}.id"})
req("Reprocess capture", "POST", "/api/v1/captures/{{pdfCaptureId}}/reprocess")
req("Reject capture", "POST", "/api/v1/captures/{{pdfCaptureId}}/reject", {"reason": "Duplicate upload"})

# ---------------------------------------------------------------- 11 employees
folder("11 Employees & advances", "Daily or monthly wage, hourly and shift overtime rates. Advances are recovered by payroll.")
week_pre = [
    "if (!pm.collectionVariables.get('weekSet')) {",
    "  const base = new Date(Date.UTC(2019, 0, 7));",
    "  base.setUTCDate(base.getUTCDate() + 7 * Math.floor(Math.random() * 300));",
    "  const iso = d => d.toISOString().substring(0, 10);",
    "  const day = n => { const d = new Date(base); d.setUTCDate(d.getUTCDate() + n); return iso(d); };",
    "  pm.collectionVariables.set('weekStart', day(0)); pm.collectionVariables.set('wd1', day(0)); pm.collectionVariables.set('wd2', day(1));",
    "  pm.collectionVariables.set('wd3', day(2)); pm.collectionVariables.set('wd4', day(3)); pm.collectionVariables.set('advanceDate', day(-1)); pm.collectionVariables.set('weekEnd', day(6));",
    "  pm.collectionVariables.set('weekSet', 'yes');",
    "}"]
req("Create employee", "POST", "/api/v1/employees", {"fullName": "Imran Khan {{$timestamp}}", "role": "Mason", "phone": "9845000003", "email": None, "joiningDate": "2018-01-01", "wageType": "Daily",
    "dailyRate": 900, "monthlySalary": 0, "hourlyOtRate": 120, "shiftOtRate": 400, "payeeDetails": "UPI imran@upi", "isActive": True, "notes": None},
    status=201, save={"employeeId": f"{D}.id"}, prerequest=["pm.collectionVariables.unset('weekSet');"] + week_pre,
    desc="Pre-request script picks a random past week so repeated runs never collide with an earlier payroll run.")
req("List employees", "GET", "/api/v1/employees?isActive=true")
req("Get employee", "GET", "/api/v1/employees/{{employeeId}}")
req("Update employee", "PUT", "/api/v1/employees/{{employeeId}}", {"fullName": "Imran Khan {{$timestamp}}", "role": "Mason / Driver", "phone": "9845000003", "email": None, "joiningDate": "2018-01-01",
    "wageType": "Daily", "dailyRate": 900, "monthlySalary": 0, "hourlyOtRate": 120, "shiftOtRate": 400, "payeeDetails": "UPI imran@upi", "isActive": True, "notes": None})
req("Pay advance", "POST", "/api/v1/employees/{{employeeId}}/advances", {"advanceDate": "{{advanceDate}}", "amount": 1000, "reason": "Festival advance", "cashAccountId": "{{cashAccountId}}"},
    status=201, headers=idem())
req("Pay second advance", "POST", "/api/v1/employees/{{employeeId}}/advances", {"advanceDate": "{{advanceDate}}", "amount": 300, "reason": "Entered by mistake", "cashAccountId": "{{cashAccountId}}"},
    status=201, save={"advance2Id": f"{D}.id"})
req("Cancel advance", "POST", "/api/v1/employees/{{employeeId}}/advances/{{advance2Id}}/cancel", {"reason": "Duplicate"})
req("List advances", "GET", "/api/v1/employees/{{employeeId}}/advances")

# ---------------------------------------------------------------- 12 attendance
folder("12 Attendance", "One record per employee per date. Status FullDay | HalfDay | Absent | Leave; optional project allocation.")
req("Create attendance", "POST", "/api/v1/attendance", {"employeeId": "{{employeeId}}", "workDate": "{{wd1}}", "status": "FullDay", "projectId": "{{projectId}}", "overtimeHours": 2, "overtimeShifts": 0, "note": None},
    status=201, save={"attendanceId": f"{D}.id"})
req("Get attendance", "GET", "/api/v1/attendance/{{attendanceId}}")
req("Update attendance", "PUT", "/api/v1/attendance/{{attendanceId}}", {"status": "FullDay", "projectId": "{{projectId}}", "overtimeHours": 2, "overtimeShifts": 0, "note": "Slab casting"})
req("Bulk attendance", "POST", "/api/v1/attendance/bulk", {"overwriteExisting": False, "records": [
    {"employeeId": "{{employeeId}}", "workDate": "{{wd2}}", "status": "FullDay", "projectId": "{{projectId}}", "overtimeHours": 0, "overtimeShifts": 1, "note": None},
    {"employeeId": "{{employeeId}}", "workDate": "{{wd3}}", "status": "HalfDay", "projectId": "{{projectId}}", "overtimeHours": 0, "overtimeShifts": 0, "note": None},
    {"employeeId": "{{employeeId}}", "workDate": "{{wd4}}", "status": "Absent", "projectId": None, "overtimeHours": 0, "overtimeShifts": 0, "note": None}]})
req("List attendance", "GET", "/api/v1/attendance?employeeId={{employeeId}}&from={{wd1}}&to={{wd4}}")

# ---------------------------------------------------------------- 13 payroll
folder("13 Payroll", "Generate (immutable snapshot) → approve → mark paid. Paying writes the cashbook and project labour.")
req("Create deduction", "POST", "/api/v1/payroll/deductions", {"employeeId": "{{employeeId}}", "deductionDate": "{{wd2}}", "amount": 100, "reason": "Damaged tool", "isApproved": True},
    status=201, save={"deductionId": f"{D}.id"})
req("Update deduction", "PUT", "/api/v1/payroll/deductions/{{deductionId}}", {"employeeId": "{{employeeId}}", "deductionDate": "{{wd2}}", "amount": 150, "reason": "Damaged tool", "isApproved": True})
req("Create spare deduction", "POST", "/api/v1/payroll/deductions", {"employeeId": "{{employeeId}}", "deductionDate": "2030-01-01", "amount": 50, "reason": "Spare", "isApproved": True},
    status=201, save={"spareDeductionId": f"{D}.id"})
req("Delete spare deduction", "DELETE", "/api/v1/payroll/deductions/{{spareDeductionId}}", status=204)
req("List deductions", "GET", "/api/v1/payroll/deductions?employeeId={{employeeId}}")
req("Generate weekly payroll", "POST", "/api/v1/payroll/weeks/generate", {"weekStart": "{{weekStart}}", "employeeIds": ["{{employeeId}}"], "notes": "Postman run"}, headers=idem(),
    save={"runId": f"{D}.run.id", "paymentId": f"{D}.payments.find(p => p.employeeId === pm.collectionVariables.get('employeeId')).id"},
    tests=["const pay = json.data.payments.find(p => p.employeeId === pm.collectionVariables.get('employeeId'));",
           "pm.test('2.5 units × 900 + OT (2 h × 120 + 1 shift × 400) − 1,000 advance − 150 deduction', () => pm.expect(pay.netPay).to.eql(2250 + 640 - 1000 - 150));"])
req("Payroll weeks", "GET", "/api/v1/payroll/weeks?from={{weekStart}}&to={{weekEnd}}")
req("Get payroll run", "GET", "/api/v1/payroll/runs/{{runId}}")
req("Approve payroll run", "POST", "/api/v1/payroll/runs/{{runId}}/approve", headers=idem())
req("Mark payment paid", "POST", "/api/v1/payroll/payments/{{paymentId}}/mark-paid", {"paidDate": "{{wd4}}", "mode": "Upi", "cashAccountId": "{{cashAccountId}}", "paymentReference": "UPI-{{$timestamp}}"},
    headers=idem())
req("Payroll run PDF", "GET", "/api/v1/payroll/runs/{{runId}}/pdf")

# ---------------------------------------------------------------- 14 vehicles
folder("14 Vehicles", "Income and categorised expenses; margin = income − expenses. Expenses can be allocated to a project.")
req("Create vehicle", "POST", "/api/v1/vehicles", {"name": "Tata 407", "vehicleType": "Truck", "registrationNumber": "KA{{$timestamp}}", "model": "Tata 407 Gold SFC", "ownership": "Owned",
    "operatorEmployeeId": "{{employeeId}}", "operatorName": None, "status": "Active", "notes": None}, status=201, save={"vehicleId": f"{D}.id"})
req("List vehicles", "GET", "/api/v1/vehicles")
req("Get vehicle", "GET", "/api/v1/vehicles/{{vehicleId}}")
req("Update vehicle", "PUT", "/api/v1/vehicles/{{vehicleId}}", {"name": "Tata 407", "vehicleType": "Truck", "registrationNumber": "KA{{$timestamp}}", "model": "Tata 407 Gold SFC", "ownership": "Owned",
    "operatorEmployeeId": "{{employeeId}}", "operatorName": None, "status": "Active", "notes": "Site material transport"})
req("Record income", "POST", "/api/v1/vehicles/{{vehicleId}}/transactions", {"transactionDate": "2026-10-20", "direction": "Income", "category": "Income", "amount": 12000, "projectId": None,
    "attachmentId": None, "cashAccountId": "{{bankAccountId}}", "mode": "Bank", "description": "Hire to a neighbouring site"}, status=201, headers=idem())
req("Record fuel (allocated to project)", "POST", "/api/v1/vehicles/{{vehicleId}}/transactions", {"transactionDate": "2026-10-20", "direction": "Expense", "category": "Fuel", "amount": 2500,
    "projectId": "{{projectId}}", "attachmentId": None, "cashAccountId": "{{cashAccountId}}", "mode": "Cash", "description": "Diesel"}, status=201, save={"vehicleTxnId": f"{D}.id"})
req("Correct transaction", "PUT", "/api/v1/vehicles/{{vehicleId}}/transactions/{{vehicleTxnId}}", {"transactionDate": "2026-10-20", "direction": "Expense", "category": "Fuel", "amount": 2600,
    "projectId": "{{projectId}}", "attachmentId": None, "cashAccountId": "{{cashAccountId}}", "mode": "Cash", "description": "Diesel (corrected)"})
req("Record toll", "POST", "/api/v1/vehicles/{{vehicleId}}/transactions", {"transactionDate": "2026-10-21", "direction": "Expense", "category": "Toll", "amount": 350, "projectId": None,
    "attachmentId": None, "cashAccountId": "{{cashAccountId}}", "mode": "Cash", "description": "NH toll"}, status=201, save={"tollTxnId": f"{D}.id"})
req("Void transaction", "DELETE", "/api/v1/vehicles/{{vehicleId}}/transactions/{{tollTxnId}}?reason=Duplicate", status=204)
req("Vehicle transactions & margin", "GET", "/api/v1/vehicles/{{vehicleId}}/transactions?from=2026-10-01&to=2026-10-31",
    tests=["pm.test('margin 12,000 − 2,600', () => pm.expect(json.data.margin).to.eql(9400));"])

# ---------------------------------------------------------------- 15 assets and expenses
folder("15 Assets & expenses", "Asset, Overhead (never forced into a project) and SiteExpense (requires a project).")
req("Create overhead", "POST", "/api/v1/assets-and-expenses", {"kind": "Overhead", "name": "Office rent - October", "category": "Rent", "entryDate": "2026-10-05", "quantity": 1, "amount": 12000,
    "vendorId": None, "vendorName": None, "condition": None, "attachmentId": None, "projectId": None, "vehicleId": None, "cashAccountId": "{{bankAccountId}}", "mode": "Bank", "notes": None, "paidFromCashAccount": True},
    status=201, headers=idem(), save={"expenseId": f"{D}.id"})
req("Create asset", "POST", "/api/v1/assets-and-expenses", {"kind": "Asset", "name": "Concrete mixer", "category": "Equipment", "entryDate": "2026-10-06", "quantity": 1, "amount": 45000,
    "vendorId": None, "vendorName": "Sai Machinery", "condition": "New", "attachmentId": None, "projectId": None, "vehicleId": None, "cashAccountId": "{{bankAccountId}}", "mode": "Bank", "notes": None, "paidFromCashAccount": True},
    status=201)
req("Create site expense (on credit from vendor)", "POST", "/api/v1/assets-and-expenses", {"kind": "SiteExpense", "name": "Scaffolding hire", "category": "Hire", "entryDate": "2026-10-07", "quantity": 1,
    "amount": 3000, "vendorId": "{{vendorId}}", "vendorName": None, "condition": None, "attachmentId": None, "projectId": "{{projectId}}", "vehicleId": None, "cashAccountId": None, "mode": None,
    "notes": None, "paidFromCashAccount": False}, status=201, save={"siteExpenseId": f"{D}.id"})
req("List assets & expenses", "GET", "/api/v1/assets-and-expenses?from=2026-10-01&to=2026-10-31")
req("Get asset or expense", "GET", "/api/v1/assets-and-expenses/{{expenseId}}")
req("Correct expense", "PUT", "/api/v1/assets-and-expenses/{{expenseId}}", {"kind": "Overhead", "name": "Office rent - October", "category": "Rent", "entryDate": "2026-10-05", "quantity": 1, "amount": 12500,
    "vendorId": None, "vendorName": None, "condition": None, "attachmentId": None, "projectId": None, "vehicleId": None, "cashAccountId": "{{bankAccountId}}", "mode": "Bank", "notes": "Revised rent", "paidFromCashAccount": True})
req("Void site expense", "DELETE", "/api/v1/assets-and-expenses/{{siteExpenseId}}?reason=Returned%20scaffolding", status=204)

# ---------------------------------------------------------------- 16 reports
folder("16 Reports", "Shared figures for dashboard, PDF, XLSX and CSV. Every report states range, timezone, filters and inclusions.")
req("Dashboard", "GET", "/api/v1/reports/dashboard?from=2026-10-01&to=2026-10-31")
req("Project statement", "GET", "/api/v1/reports/projects/{{projectId}}/statement?from=2026-10-01&to=2026-12-31")
req("Vendor statement", "GET", "/api/v1/reports/vendors/{{vendorId}}/statement?from=2026-09-01&to=2026-12-31")
req("Payroll report", "GET", "/api/v1/reports/payroll?from={{weekStart}}&to={{weekEnd}}&employeeId={{employeeId}}")
req("Vehicle report", "GET", "/api/v1/reports/vehicles?from=2026-10-01&to=2026-10-31")
req("Cashbook report", "GET", "/api/v1/reports/cashbook?from=2026-10-01&to=2026-10-31")
req("Profit and loss (business)", "GET", "/api/v1/reports/profit-loss?from=2026-10-01&to=2026-10-31")
req("Profit and loss (project)", "GET", "/api/v1/reports/profit-loss?from=2026-10-01&to=2026-12-31&projectId={{projectId}}")

# ---------------------------------------------------------------- 17 exports and shares
folder("17 Exports, shares & files", "Export jobs (pdf/xlsx/csv) with short-lived signed downloads; revocable expiring shares.")
req("Export project statement (xlsx)", "POST", "/api/v1/exports", {"reportType": "ProjectStatement", "format": "Xlsx", "from": "2026-10-01", "to": "2026-12-31", "projectId": "{{projectId}}",
    "vendorId": None, "employeeId": None, "vehicleId": None, "accountId": None, "quotationId": None, "settlementId": None, "payrollRunId": None, "includeAttachments": True},
    status=201, headers=idem(), save={"exportId": f"{D}.id", "exportUrl": f"{D}.downloadUrl"})
req("Export profit & loss (csv)", "POST", "/api/v1/exports", {"reportType": "ProfitLoss", "format": "Csv", "from": "2026-10-01", "to": "2026-10-31", "projectId": None, "vendorId": None,
    "employeeId": None, "vehicleId": None, "accountId": None, "quotationId": None, "settlementId": None, "payrollRunId": None, "includeAttachments": False}, status=201)
req("Export quotation (pdf)", "POST", "/api/v1/exports", {"reportType": "Quotation", "format": "Pdf", "from": None, "to": None, "projectId": None, "vendorId": None, "employeeId": None,
    "vehicleId": None, "accountId": None, "quotationId": "{{quotationId}}", "settlementId": None, "payrollRunId": None, "includeAttachments": False}, status=201, save={"pdfExportId": f"{D}.id"})
req("Get export", "GET", "/api/v1/exports/{{exportId}}")
req("List exports", "GET", "/api/v1/exports?page=1&pageSize=10")
req("Download export (signed URL, no auth)", "GET", "", auth=False, raw_url="{{baseUrl}}{{exportUrl}}")
req("Create share link", "POST", "/api/v1/shares", {"exportId": "{{pdfExportId}}", "attachmentId": None, "expiresInHours": 24, "label": "Quotation for client"},
    status=201, save={"shareId": f"{D}.id", "shareUrl": f"{D}.url"})
req("List shares", "GET", "/api/v1/shares")
req("Open share (anonymous)", "GET", "", auth=False, raw_url="{{baseUrl}}{{shareUrl}}")
req("Revoke share", "DELETE", "/api/v1/shares/{{shareId}}", status=204)
req("Open revoked share → 404", "GET", "", auth=False, raw_url="{{baseUrl}}{{shareUrl}}", status=404)
req("File info", "GET", "/api/v1/files/{{fileId}}/info")
req("Download file (bearer)", "GET", "/api/v1/files/{{fileId}}")

# ---------------------------------------------------------------- 18 settlement
folder("18 Settlement & reopen", "Preview → draft → finalize (PDF certificate, project closed) → reopen (Owner, with reason).")
req("Settlement preview", "GET", "/api/v1/projects/{{projectId}}/settlement-preview")
req("Create settlement draft", "POST", "/api/v1/projects/{{projectId}}/settlements", {"settlementDate": "2026-10-31", "notes": "Postman run"}, status=201, save={"settlementId": f"{D}.id"})
req("Get settlement", "GET", "/api/v1/settlements/{{settlementId}}")
req("List project settlements", "GET", "/api/v1/projects/{{projectId}}/settlements")
req("Finalize settlement (closes project)", "POST", "/api/v1/settlements/{{settlementId}}/finalize", headers=idem(),
    tests=["pm.test('finalized', () => pm.expect(json.data.status).to.eql('Finalized'));"])
req("Settlement certificate PDF", "GET", "/api/v1/settlements/{{settlementId}}/pdf")
req("Posting to closed project → 409 PROJECT_CLOSED", "POST", "/api/v1/projects/{{projectId}}/advances", {"receivedDate": "2026-11-01", "amount": 1, "mode": "Cash", "cashAccountId": None, "reference": None, "notes": None},
    status=409, tests=["pm.test('PROJECT_CLOSED', () => pm.expect(json.error.code).to.eql('PROJECT_CLOSED'));"])
req("Reopen project (Owner)", "POST", "/api/v1/projects/{{projectId}}/reopen", {"reason": "Client requested extra work"})

# ---------------------------------------------------------------- 19 audit + cleanup
folder("19 Audit & cleanup", "Audit trail with actor, reason and before/after JSON. Archive/delete endpoints.")
req("Audit trail", "GET", "/api/v1/audit?action=project.&page=1&pageSize=20")
req("Archive vendor", "DELETE", "/api/v1/vendors/{{vendorId}}", status=204)
req("Archive employee", "DELETE", "/api/v1/employees/{{employeeId}}", status=204)
req("Delete/archive client", "DELETE", "/api/v1/clients/{{clientId}}", tests=["pm.test('archived because it has projects', () => pm.expect(json.data.archived).to.eql(true));"])

# ---------------------------------------------------------------- 20 errors
folder("20 Error examples", "The standard error envelope: { error: { code, message, fields, traceId } }.")
req("Validation error → 400", "POST", "/api/v1/clients", {"name": "", "email": "not-an-email"}, status=400,
    tests=["pm.test('VALIDATION_ERROR with fields', () => { pm.expect(json.error.code).to.eql('VALIDATION_ERROR'); pm.expect(json.error.fields).to.have.property('name'); });"])
req("Unauthenticated → 401", "GET", "/api/v1/projects", auth=False, status=401)
req("Not found → 404", "GET", "/api/v1/projects/00000000-0000-0000-0000-000000000000", status=404)
req("Duplicate attendance → 409", "POST", "/api/v1/attendance", {"employeeId": "{{employeeId}}", "workDate": "{{wd1}}", "status": "FullDay", "projectId": None, "overtimeHours": 0, "overtimeShifts": 0, "note": None},
    status=[409, 404], desc="409 DUPLICATE_RECORD for an active employee (404 here because the previous folder archived the employee).")
req("Invalid state → 409", "POST", "/api/v1/payroll/payments/{{paymentId}}/cancel", {"reason": "Too late"}, status=409,
    tests=["pm.test('INVALID_STATE', () => pm.expect(json.error.code).to.eql('INVALID_STATE'));"])
req("Other tenant cannot see this project → 404", "GET", "/api/v1/projects/{{projectId}}", status=404, headers={"Authorization": "Bearer {{otherTenantToken}}"}, auth=False)

folder("21 Logout", "Revokes the refresh token.")
req("Logout", "POST", "/api/v1/auth/logout", {"refreshToken": "{{refreshToken}}"}, status=204)

# ---------------------------------------------------------------- assemble
variables = ["baseUrl", "ownerEmail", "ownerPassword", "accessToken", "refreshToken", "userId", "businessId", "otherTenantToken", "memberUserId", "clientId", "projectId", "fileId", "fileUrl",
             "quotationId", "revisionId", "variationId", "cashAccountId", "bankAccountId", "pettyAccountId", "cashEntryId", "vendorId", "billId", "bill2Id", "captureId", "voiceCaptureId",
             "pdfCaptureId", "employeeId", "advance2Id", "weekStart", "wd1", "wd2", "wd3", "wd4", "weekEnd", "advanceDate", "weekSet", "attendanceId", "deductionId", "spareDeductionId", "runId",
             "paymentId", "vehicleId", "vehicleTxnId", "tollTxnId", "expenseId", "siteExpenseId", "exportId", "exportUrl", "pdfExportId", "shareId", "shareUrl", "settlementId"]
defaults = {"baseUrl": "http://localhost:5020", "ownerEmail": "owner@heavenarchitecture.local", "ownerPassword": "Owner@12345"}
count = sum(len(f["item"]) for f in folders)
collection = {
    "info": {"_postman_id": str(uuid.uuid5(uuid.NAMESPACE_URL, "heaven-architecture-workledger-operations")),
             "name": "Heaven Architecture WorkLedger Operations API",
             "description": (f"{count} requests covering every endpoint of the WorkLedger Operations API (.NET 10).\n\n"
                             "Run top to bottom (Collection Runner or `newman run`). It logs in as the seeded owner, creates its own client, project, quotations, "
                             "vendor, bills, captures, employee, payroll, vehicle, expenses, exports, shares and a settlement, and saves every id it needs.\n\n"
                             "Envelope: success `{ data, meta }`, error `{ error: { code, message, fields, traceId } }`.\n"
                             "Send `Idempotency-Key` on posting endpoints (already set to `{{$guid}}` where supported).\n"
                             "Multipart requests use files from `docs/postman/samples` (set the Postman working directory to `docs/postman`)."),
             "schema": "https://schema.getpostman.com/json/collection/v2.1.0/collection.json"},
    "auth": {"type": "bearer", "bearer": [{"key": "token", "value": "{{accessToken}}", "type": "string"}]},
    "item": folders,
    "variable": [{"key": k, "value": defaults.get(k, "")} for k in variables]}
env = {"id": str(uuid.uuid5(uuid.NAMESPACE_URL, "heaven-architecture-workledger-local")), "name": "WorkLedger Local",
       "values": [{"key": "baseUrl", "value": "http://localhost:5020", "enabled": True},
                  {"key": "ownerEmail", "value": "owner@heavenarchitecture.local", "enabled": True},
                  {"key": "ownerPassword", "value": "Owner@12345", "enabled": True}],
       "_postman_variable_scope": "environment"}
json.dump(collection, open(f"{OUT_DIR}/HeavenArchitecture.postman_collection.json", "w", encoding="utf-8"), indent=2, ensure_ascii=False)
json.dump(env, open(f"{OUT_DIR}/WorkLedger.local.postman_environment.json", "w", encoding="utf-8"), indent=2, ensure_ascii=False)
print("requests:", count)
