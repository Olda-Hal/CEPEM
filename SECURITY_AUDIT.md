# Bezpečnostní audit — CEPEM a CEPEM-website

Datum: 2026-12-01
Rozsah: `CEPEM` (DatabaseAPI, HealthcareAPI, frontend, deploy) a `CEPEM-website`
(React + FastAPI).
Metoda: ruční revize kódu a konfigurace, kontrola závislostí
(`dotnet list package --vulnerable`, `npm audit`, `pip-audit`), kontrola
Docker/nginx konfigurace a ověření běžícího stacku. Nebyl proveden
penetrační test ani aktivní exploitace.

Legenda: **Kritická / Vysoká / Střední / Nízká / Informativní**.
Stav: **Opraveno**, **Mitigováno**, **Otevřeno**.

---

## 1. Souhrn

| ID | Závažnost | Stav | Nález |
|---|---|---|---|
| SEC-01 | Kritická | Mitigováno | Široký service key + actorless přístup k datům |
| SEC-02 | Vysoká | Otevřeno | Veřejné rezervace bez anti-spamu/verifikace |
| SEC-03 | Vysoká | Otevřeno | Web v Dockeru bez TLS/security headers, porty na 0.0.0.0 |
| SEC-04 | Vysoká | Otevřeno | Chybí GDPR souhlas; pending PII nešifrované |
| SEC-05 | Střední | Otevřeno | JWT + refresh token v localStorage, 7denní bez rotace |
| SEC-06 | Střední | Otevřeno | Žádné MFA ani per-účet lockout |
| SEC-07 | Střední | Opraveno | Zranitelný SixLabors.ImageSharp přes PdfSharpCore |
| SEC-08 | Střední | Opraveno | 12 známých zranitelností Starlette (FastAPI) |
| SEC-09 | Střední | Částečně | Vývojové npm závislosti (vitest/tinypool/nested vite) |
| SEC-10 | Střední | Otevřeno | Hardcoded DB heslo v `appsettings.json` |
| SEC-11 | Střední | Otevřeno | Kontejnery běží jako root |
| SEC-12 | Střední | Otevřeno | FastAPI leakuje upstream URL a chyby |
| SEC-13 | Střední | Otevřeno | Sdílené secrety v `.env`, bez rotace/secret manageru |
| SEC-14 | Střední | Otevřeno | ForwardedHeaders důvěřuje celým privátním rozsahům |
| SEC-15 | Střední | Otevřeno | Chybí serverová validace veřejných vstupů |
| SEC-16 | Střední | Otevřeno | Dev compose na 0.0.0.0 + dev Grafana admin/admin |
| SEC-17 | Nízká | Otevřeno | Není atomické `MarkUsedAsync` u intake odkazu |
| SEC-18 | Nízká | Otevřeno | Race v generování UID |
| SEC-19 | Nízká | Otevřeno | `window.open` bez `noopener` u blob URL |
| SEC-20 | Nízká | Otevřeno | Nginx bez `limit_req`, COOP/CORP |
| SEC-21 | Nízká | Otevřeno | `AllowedHosts: "*"` |
| SEC-22 | Nízká | Částečně | 2 vývojové advisories ve webu (esbuild/qs) |
| SEC-23 | Informativní | Otevřeno | AI/OCR zpracovává untrusted PDF |

---

## 2. Kritické a vysoké nálezy

### SEC-01 — Široký service key a actorless přístup k datům (Kritická, mitigováno)

**Co bylo špatně.** DatabaseAPI důvěřuje voláním s `X-Service-Key` a identitu
aktéra čte pouze z `X-Actor-Employee-Id`. Když aktér chybí, vrátí
`EmployeeScopeService.GetActorScopeAsync()` prázdný scope a `PatientScope.Apply`
v takovém případě **nefiltruje**:

- `backend/DatabaseAPI/Utils/PatientScope.cs:14-19` — `if (!actor.IsScopedAdmin) return query;`
- `backend/DatabaseAPI/Controllers/PatientsController.cs:98-128` — search používá tento scope.
- `backend/DatabaseAPI/Services/EmployeeScopeService.cs:83-88` — bez hlavičky vrací prázdné role.

Veřejný web (CEPEM-website) původně dostával **stejný** `SERVICE_AUTH_KEY`
jako gateway. Kompromitace veřejně dostupného FastAPI backendu by tak umožnila
číst celou databázi pacientů přes `/api/patients/search` bez aktéra.

**Dopad.** Únik celé pacientské databáze (jména, UID, kontakty), zneužití
staff endpointů (např. `/api/auth/logout/{id}`), pokud by útočník získal klíč.

**Provedená mitigace (2026-12-01).**
- `ServiceAuthMiddleware` nyní přijímá dva klíče:
  - `SERVICE_AUTH_KEY` — plný gateway klíč (HealthcareAPI),
  - `PUBLIC_SERVICE_KEY` — pouze `/api/public/*`, jinak 403.
- Web používá výhradně `PUBLIC_SERVICE_KEY`; `.env.example`, compose a README
  jsou upravené.
- Přidány testy `backend/DatabaseAPI.Tests/Middleware/ServiceAuthMiddlewareTests.cs`.
- Ověřeno na běžícím stacku: veřejný klíč → `/api/public/hospitals` 200,
  `/api/patients/search` 403, `/api/reservations/slots/...` 403,
  `/api/auth/logout/999` 403.

**Zbytkové riziko / doporučení.**
- Zavést **default-deny pro actorless volání** mimo `/api/public/*` a health
  (např. vyžadovat `X-Actor-Employee-Id` u datových endpointů). Tím se riziko
  sníží i při úniku gateway klíče.
- Zvážit oddělení klíčů i pro HealthcareAPI (read-only vs write) a jejich
  rotaci.

### SEC-02 — Veřejné rezervace bez anti-spamu (Vysoká, otevřeno)

**Kde.** `CEPEM-website/backend/app/main.py` (`/api/hospitals/{id}/slots/{slotId}/book`),
`backend/DatabaseAPI/Controllers/PublicReservationsController.cs`.

**Problém.** Kdokoli může libovolně vytvářet požadavky na volné sloty. Neexistuje
rate limit, CAPTCHA, honeypot ani ověření e-mailu. Útočník může:
- zablokovat všechny volné termíny (denial of availability),
- zaplavit DB pending PII (jméno/e-mail/telefon),
- zadat e-maily/telefony třetích osob.

**Doporučení.** Rate limit per IP + per e-mail/telefon, honeypot/CAPTCHA,
ověřovací e-mail před vytvořením požadavku, maximální počet pending žádostí na
IP/e-mail, alerting na anomálie.

### SEC-03 — Web v Dockeru bez TLS a security headers (Vysoká, otevřeno)

**Kde.** `CEPEM-website/docker-compose.yml` (backend `0.0.0.0:8001`, frontend
`0.0.0.0:3011`), `CEPEM-website/Dockerfile` (Vite preview server).

**Problém.** Compose publikuje FastAPI i frontend přímo na všechna rozhraní.
Vite preview neposílá CSP/HSTS/X-Frame-Options. Pokud se web nevystaví přes
TLS reverse proxy, jsou data i service key provozovány po HTTP a backend je
přímo dostupný (obchází případné nginx rate limiting).

**Doporučení.**
- Backend bindovat na `127.0.0.1` a vystavit jen přes nginx s TLS.
- Přidat HSTS, CSP, X-Content-Type-Options, X-Frame-Options, Referrer-Policy,
  Permissions-Policy (analogicky k `nginx-reverse-proxy.conf`).
- `VITE_API_BASE_URL` nastavit na HTTPS.

### SEC-04 — GDPR souhlas a pending PII (Vysoká, otevřeno)

**Kde.** `CEPEM-website/src/pages/Reservation.tsx`,
`backend/DatabaseAPI/DatabaseModels/ReservationSlot.cs` (`PendingFirstName`,
`PendingLastName`, `PendingEmail`, `PendingPhoneNumber`).

**Problém.** Formulář sbírá jméno, e-mail a telefon bez checkboxu souhlasu a bez
odkazu na zásady. Nově se tyto údaje ukládají ke slotu **ještě před potvrzením**
a leží v DB bez šifrování (na rozdíl od dokumentů/fotek). Jde o osobní údaje
třetích osob, které mohou být zadány i bez jejich vědomí.

**Doporučení.** Doplnit explicitní souhlas (verze + čas + IP), odkaz na GDPR,
možnost odmítnutí; zvážit šifrování pending polí nebo jejich přesun do
oddělené tabulky s retencí; mazat nepotvrzené žádosti po X dnech.

### SEC-05 — Tokeny v localStorage a dlouhý refresh token (Střední, otevřeno)

**Kde.** `frontend/src/utils/api.ts:37,77-78` (access + refresh token
v `localStorage`), `backend/HealthcareAPI/Services/AuthService.cs:167-168`
(refresh token 7 dní), `AuthService.cs:238-285` (nový refresh bez invalidace
starého).

**Problém.** Při XSS lze ukrást oba tokeny. Refresh token je stateless JWT
s 7denní platností; rotace s detekcí opakovaného použití není. Logout sice
zvyšuje `AccessControlVersion` a tím revokuje vše, ale krádež bez logoutu
zůstává platná.

**Doporučení.** Zvážit HttpOnly/Secure/SameSite cookie pro refresh token,
zavést rotaci refresh tokenů a serverovou denylist/reuse detection, zkrátit
životnost, případně vázat token na zařízení.

### SEC-06 — Chybí MFA a per-účet lockout (Střední, otevřeno)

**Kde.** `backend/HealthcareAPI/Program.cs:237-275` (rate limit per IP),
`PasswordPolicy` (8 znaků, písmeno + číslice).

**Problém.** Admin a zdravotnický personál mají vysoce citlivý přístup, ale
autentizace je pouze heslo. Rate limit je per IP (600/min globálně, 10/min
login); distribuovaný útok nebo mnoho IP lockout neřeší. Chybí MFA pro
SysAdmin/Admin.

**Doporučení.** MFA/TOTP pro administrátory, per-account progressive delay /
lockout, kontrola proti uniklým heslům, notifikace o novém přihlášení.

---

## 3. Střední nálezy

### SEC-07 — Zranitelný ImageSharp přes PdfSharpCore (Opraveno)

`PdfSharpCore 1.3.65` táhl `SixLabors.ImageSharp 1.0.4` s vysokou zranitelností
(GHSA-65x7-c272-7g7r). PDF generování bylo přesunuto na `PDFsharp 6.1.1`
(MIT, bez ImageSharp) s DejaVu font resolverem. `dotnet list package
--vulnerable` je nyní čisté.

### SEC-08 — Zranitelný Starlette/FastAPI (Opraveno)

`fastapi==0.116.1` / `starlette==0.47.3` mělo 12 známých advisories
(`pip-audit`). Aktualizováno na `fastapi==0.165.0` (starlette 1.10.0), audit
bez nálezů, backend ověřen proti živému DatabaseAPI.

### SEC-09 — Vývojové npm závislosti (Částečně)

`npm audit` v CEPEM frontendu po opravách hlásí 3 critical + 1 high, všechny
ve vývojových nástrojích: `vitest`, `tinypool`, `@vitest/coverage-v8` a
nested `vite@5.4.21`. Nejde o runtime produkčního bundlu, ale doporučujeme
upgradovat Vitest (npm install selhával na interní chybě `edgesOut`; zkusit
čistou instalaci / obnovit lockfile). `i18next` a top-level `vite` už jsou
opravené.

### SEC-10 — Hardcoded DB heslo v appsettings (Otevřeno)

`backend/DatabaseAPI/appsettings.json:3` a `appsettings.Development.json:3`
obsahují `Password=cepem_password`. V produkci se sice přepisuje env
proměnnou, ale jde o veřejně známý default. Doporučení: odstranit connection
string z gitu, používat pouze env/secret a v dev examplech používat zřejmý
placeholder.

### SEC-11 — Kontejnery běží jako root (Otevřeno)

`backend/DatabaseAPI/Dockerfile` (finální stage bez `USER`),
`CEPEM-website/backend/Dockerfile`, `CEPEM-website/Dockerfile` (node) běží
jako root. HealthcareAPI už používá `USER app`, CEPEM frontend
`nginx-unprivileged`. Doporučení: přidat neprivilegovaného uživatele,
`read_only` root filesystem, `cap_drop: [ALL]`, `no-new-privileges`.

### SEC-12 — FastAPI leakuje upstream detaily (Otevřeno)

`CEPEM-website/backend/app/main.py` vrací v `HTTPException.detail` pole
`database_api_error`, `upstream` a `path`. Browser tak vidí interní hostname
(`http://database-api:5001`) a těla chyb. Doporučení: logovat detail
server-side, klientovi vracet obecný kód (`booking_failed`, `slot_unavailable`).

### SEC-13 — Sdílené secrety v .env (Otevřeno)

`SERVICE_AUTH_KEY`, `PUBLIC_SERVICE_KEY`, `JWT_SECRET_KEY`, šifrovací klíče
a DB credentials jsou v `.env` (v Dockeru dostupné přes `docker inspect`).
Soubor je správně mimo git a s právy 600, ale chybí secret manager a rotace.
Doporučení: Docker secrets / vault, pravidelná rotace, dokumentovaný postup
při kompromitaci.

### SEC-14 — ForwardedHeaders a privátní rozsahy (Otevřeno)

`backend/Shared/ForwardedHeadersSetup.cs:14-35` důvěřuje `10/8`, `172.16/12`,
`192.168/16`. Kdokoli v těchto sítích (nebo kontejner na `cepem_network`) může
podstrčit `X-Forwarded-For` a ovlivnit rate limiting/audit IP. V produkci je
API na loopbacku, ale doporučení je omezit `KnownNetworks` jen na skutečnou
proxy síť a `ForwardLimit=1`.

### SEC-15 — Chybí validace veřejných vstupů (Otevřeno)

`PublicReservationsController` nevaliduje délky jmen/e-mailu/telefonu ani
formát. Příliš dlouhý vstup skončí v EF výjimce (500) a zahlcuje logy.
`GET /slots` nemá maximální rozsah `from`–`to`. Doporučení: serverová validace
(max. délky, e-mail formát, telefon), limit rozsahu (např. 90 dní) a 400 místo
500.

### SEC-16 — Dev compose a dev Grafana (Otevřeno)

`docker-compose.yml` publikuje healthcare-api a frontend na `0.0.0.0` a
Grafana má `admin/admin` + anonymní Viewer. Jde o vývojové nastavení, ale
nesmí se dostat do produkce. Produkční compose už binduje na `127.0.0.1` a
vyžaduje `GF_SECURITY_ADMIN_*`. Doporučení: v dev dokumentaci výslovně uvést,
nestavět dev stack na veřejný server.

---

## 4. Nízké a informativní nálezy

### SEC-17 — Není atomické `MarkUsedAsync`

`backend/DatabaseAPI/Services/IntakeFormLinkService.cs:147-152` nastaví
`UsedAtUtc ??= now` a uloží. Dvě souběžná odeslání mohou projít. Doporučení:
atomický `UPDATE ... WHERE UsedAtUtc IS NULL` s kontrolou počtu řádků.

### SEC-18 — Race v UID

`backend/DatabaseAPI/Services/UidService.cs:26-53` načte všechny UID a vybere
další; dva souběžné požadavky mohou dostat stejné UID. UNIQUE constraint
existuje, ale chybí retry. Doporučení: DB sekvence/tabulka čítače nebo retry
na `DbUpdateException`.

### SEC-19 — `window.open` bez noopener

`frontend/src/pages/VisitDetailPage.tsx:218` otevírá blob URL bez
`noopener,noreferrer`. Blob je same-origin, ale jde o jednoduché zpřísnění.

### SEC-20 — Nginx hardening

`nginx-reverse-proxy.conf` má silné TLS a hlavičky (HSTS, CSP, frame-ancestors,
Referrer-Policy, Permissions-Policy) — dobré. Chybí `limit_req` (spoléhá na
app rate limiter) a COOP/CORP. Doporučení: přidat `limit_req_zone` pro
`/api/auth/login`, `/api/public/*` a dokumentovat.

### SEC-21 — `AllowedHosts: "*"`

`backend/DatabaseAPI/appsettings.json:...` a HealthcareAPI. Aplikace nemá
host-based routing, ale nastavení `AllowedHosts` je vhodné omezit na doménu.

### SEC-22 — Website npm advisories

Po `npm audit fix` a Vite 6.4.6 zbývají 2 vývojové advisories (`esbuild` low,
`qs` moderate). Nejde o produkční runtime; doporučeno dořešit při další
aktualizaci.

### SEC-23 — AI/OCR a untrusted PDF

`backend/AIService` a `DocumentTextExtractionService` zpracovávají nahrané
PDF/obrázky. Používají `ArgumentList` (bez shellu), whitelist přípon, timeouty
a temp dir, AV je fail-closed. Přesto jde o rizikový parser; doporučení:
sandbox (kontejner bez sítě, read-only FS, CPU/mem limity), pravidelná
aktualizace knihoven a fuzzing.

---

## 5. Co je naopak uděláno dobře

- **Service auth**: middleware fail-closed, constant-time porovnání; nově
  scoped `PUBLIC_SERVICE_KEY`.
- **JWT**: issuer/audience/lifetime/klíč ≥32 B v produkci, refresh token má
  `token_type=refresh` a nesmí fungovat jako access token; ACL verze revokuje
  všechny tokeny při logoutu/změně hesla/deaktivaci.
- **Rate limiting**: login 10/min, globální 600/min, write 60/min (per IP).
- **Hesla**: BCrypt s náhodným saltem, politika síly, reset token 15 min,
  hashed, single-use; intake token 256 bitů, hashed, expirace.
- **Soubory**: kontrola signatury, antivirová kontrola (fail-closed), šifrování
  fotek i dokumentů (authenticated formát, klíče fail-closed).
- **PII**: maskování telefonů, redakce cest v logách, retence audit logu.
- **Transport**: produkční nginx má TLS 1.2/1.3, HSTS, CSP, frame-ancestors,
  Referrer-Policy, Permissions-Policy; produkční porty jsou na `127.0.0.1`.
- **Závislosti**: .NET a Python po opravách bez známých zranitelností.

---

## 6. Doporučené pořadí oprav

1. **SEC-01 zbytek** — default-deny actorless přístup mimo `/api/public/*`.
2. **SEC-02, SEC-03, SEC-04** — anti-spam, TLS/headers pro web, GDPR souhlas
   a retence pending PII.
3. **SEC-05, SEC-06** — refresh token rotace/HttpOnly, MFA pro adminy.
4. **SEC-10, SEC-11, SEC-12, SEC-13** — secrets, non-root kontejnery, chybové
   odpovědi, secret manager/rotace.
5. **SEC-14 až SEC-16** — síťové zpřísnění a validace.
6. **SEC-17 až SEC-23** — drobné hardeningy a závislosti.

---

## 7. Ověření / příkazy

```bash
# .NET zranitelnosti (po opravě čisté)
dotnet list CEPEM.sln package --vulnerable --include-transitive

# Frontend a web
cd frontend && npm audit
cd ../CEPEM-website && npm audit

# Python
pip-audit -r backend/requirements.txt

# Ověření scoped klíče na běžícím stacku
curl -H "X-Service-Key: $PUBLIC_SERVICE_KEY" http://127.0.0.1:5001/api/public/hospitals
curl -H "X-Service-Key: $PUBLIC_SERVICE_KEY" http://127.0.0.1:5001/api/patients/search
```

---

## 8. Omezení auditu

- Nebyl proveden penetrační test, fuzzing ani exploitace za běhu.
- Kontrola závislostí je závislá na aktuální CVE databázi; nové advisories
  mohou přibýt.
- Část nálezů je konfigurační (TLS, porty, hesla) a závisí na způsobu nasazení.
- Byly prověřeny hlavní autentizační, datové a upload cesty; ne každý endpoint
  byl projít řádek po řádku.
- Doporučeno zopakovat audit po každé větší změně a před produkcí.
