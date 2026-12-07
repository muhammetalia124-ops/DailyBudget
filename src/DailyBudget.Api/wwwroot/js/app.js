/* DailyBudget - istemci uygulaması
 * Sunucu ile JWT (access + refresh) üzerinden konuşur, token süresi dolunca
 * sessizce yeniler; böylece kullanıcı atılmaz.
 */
(() => {
  "use strict";

  // ========== Yardımcılar ==========
  const $ = (sel, root = document) => root.querySelector(sel);
  const $$ = (sel, root = document) => [...root.querySelectorAll(sel)];

  const store = {
    get access() { return localStorage.getItem("db_access"); },
    set access(v) { v ? localStorage.setItem("db_access", v) : localStorage.removeItem("db_access"); },
    get refresh() { return localStorage.getItem("db_refresh"); },
    set refresh(v) { v ? localStorage.setItem("db_refresh", v) : localStorage.removeItem("db_refresh"); },
    get user() {
      try { return JSON.parse(localStorage.getItem("db_user") || "null"); } catch { return null; }
    },
    set user(v) { v ? localStorage.setItem("db_user", JSON.stringify(v)) : localStorage.removeItem("db_user"); },
    get guest() { return localStorage.getItem("db_guest") === "1"; },
    set guest(v) { v ? localStorage.setItem("db_guest", "1") : localStorage.removeItem("db_guest"); },
    clearAuth() { this.access = null; this.refresh = null; this.user = null; }
  };

  const state = {
    user: null,
    isGuest: false,
    page: "dashboard",
    dashboard: { year: new Date().getFullYear(), month: new Date().getMonth() + 1 },
    categories: [],
    chart: null,
    transactions: { page: 1, pageSize: 10, filters: {} },
    admin: { page: 1, pageSize: 10, search: "", tab: "users", templates: [] },
    pendingVerifyEmail: ""
  };

  const fmt = new Intl.NumberFormat("tr-TR", { style: "currency", currency: "TRY", minimumFractionDigits: 2 });
  const money = (n) => fmt.format(Number(n || 0));
  const num = (n) => new Intl.NumberFormat("tr-TR", { maximumFractionDigits: 4 }).format(Number(n || 0));
  const dateFmt = new Intl.DateTimeFormat("tr-TR", { day: "2-digit", month: "2-digit", year: "numeric" });
  const parseDate = (iso) => {
    if (!iso) return null;
    const [y, m, d] = iso.split("-").map(Number);
    return new Date(y, m - 1, d);
  };
  const dateStr = (d) => {
    const y = d.getFullYear(), m = String(d.getMonth() + 1).padStart(2, "0"), day = String(d.getDate()).padStart(2, "0");
    return `${y}-${m}-${day}`;
  };
  const todayStr = () => dateStr(new Date());
  const esc = (s) => String(s ?? "").replace(/[&<>"']/g, (c) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));
  const MONTHS = ["Ocak", "Şubat", "Mart", "Nisan", "Mayıs", "Haziran", "Temmuz", "Ağustos", "Eylül", "Ekim", "Kasım", "Aralık"];

  function toast(message, type = "info") {
    const el = document.createElement("div");
    el.className = `toast ${type}`;
    el.innerHTML = `<span>${esc(message)}</span>`;
    $("#toast-container").appendChild(el);
    setTimeout(() => { el.style.opacity = "0"; el.style.transition = "opacity .3s"; setTimeout(() => el.remove(), 300); }, 3800);
  }

  function setLoading(container, text = "Yükleniyor...") {
    container.innerHTML = `<div class="loading"><span class="spinner"></span>${esc(text)}</div>`;
  }

  function emptyState(icon, title, sub = "") {
    return `<div class="empty"><span class="empty-icon">${icon}</span><strong>${esc(title)}</strong>${sub ? `<div class="small mt">${esc(sub)}</div>` : ""}</div>`;
  }

  // ========== Tema ==========
  function applyTheme(theme) {
    document.documentElement.setAttribute("data-theme", theme);
    localStorage.setItem("db_theme", theme);
    const icon = theme === "dark" ? "☀️" : "🌙";
    ["#theme-toggle", "#auth-theme-toggle"].forEach((s) => { const el = $(s); if (el) el.textContent = icon; });
    if (state.chart) { state.chart.options.plugins.legend.labels.color = cssVar("--text"); state.chart.update(); }
  }
  function cssVar(name) { return getComputedStyle(document.documentElement).getPropertyValue(name).trim(); }
  function initTheme() {
    const saved = localStorage.getItem("db_theme") ||
      (window.matchMedia && window.matchMedia("(prefers-color-scheme: dark)").matches ? "dark" : "light");
    applyTheme(saved);
    const toggle = () => applyTheme(document.documentElement.getAttribute("data-theme") === "dark" ? "light" : "dark");
    $("#theme-toggle").addEventListener("click", toggle);
    $("#auth-theme-toggle").addEventListener("click", toggle);
  }

  // ========== API istemcisi ==========
  class ApiError extends Error {
    constructor(status, message, code) { super(message); this.status = status; this.code = code; }
  }

  let refreshing = null;

  async function refreshTokens() {
    if (refreshing) return refreshing;
    const rt = store.refresh;
    if (!rt) throw new ApiError(401, "Oturum yok", "no_session");
    refreshing = (async () => {
      const res = await fetch("/api/auth/refresh", {
        method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify({ refreshToken: rt })
      });
      if (!res.ok) throw new ApiError(401, "Oturum süresi doldu", "refresh_failed");
      const data = await res.json();
      store.access = data.accessToken;
      store.refresh = data.refreshToken;
      store.user = data.user;
      state.user = data.user;
      return data;
    })();
    try { return await refreshing; } finally { refreshing = null; }
  }

  async function request(path, { method = "GET", body, auth = true, retry = true } = {}) {
    const headers = {};
    if (body !== undefined) headers["Content-Type"] = "application/json";
    if (auth && store.access) headers["Authorization"] = `Bearer ${store.access}`;
    if (state.isGuest) headers["X-Guest-Mode"] = "1";

    let res;
    try {
      res = await fetch(path, { method, headers, body: body !== undefined ? JSON.stringify(body) : undefined });
    } catch {
      throw new ApiError(0, "Sunucuya ulaşılamadı. Bağlantını kontrol et.", "network");
    }

    if (res.status === 401 && auth && store.refresh && retry) {
      try { await refreshTokens(); } catch {
        store.clearAuth(); store.guest = false; state.user = null; state.isGuest = false;
        showAuth(); toast("Oturum sona erdi, tekrar giriş yap.", "error");
        throw new ApiError(401, "Oturum sona erdi", "session_expired");
      }
      return request(path, { method, body, auth, retry: false });
    }

    if (res.status === 204) return null;

    let data = null;
    const text = await res.text();
    if (text) { try { data = JSON.parse(text); } catch { data = text; } }

    if (!res.ok) {
      const message = (data && data.message) || `İşlem başarısız (${res.status})`;
      throw new ApiError(res.status, message, data && data.code);
    }
    return data;
  }

  const api = {
    get: (p, o) => request(p, { ...o, method: "GET" }),
    post: (p, body, o) => request(p, { ...o, method: "POST", body }),
    put: (p, body, o) => request(p, { ...o, method: "PUT", body }),
    del: (p, o) => request(p, { ...o, method: "DELETE" })
  };

  function handleError(err, fallback = "Bir hata oluştu.") {
    if (!err) return;
    if (err.code === "guest_forbidden") { toast("Bunun için kayıt olmalısın.", "info"); return; }
    if (err.code === "session_expired") return;
    toast(err.message || fallback, "error");
  }

  // ========== Modal ==========
  const modalRoot = $("#modal-root");
  let modalEscHandler = null;

  function openModal({ title, bodyHtml, footerHtml = "", onMount }) {
    $("#modal-title").textContent = title;
    $("#modal-body").innerHTML = bodyHtml;
    $("#modal-foot").innerHTML = footerHtml;
    modalRoot.classList.remove("hidden");
    document.body.style.overflow = "hidden";
    modalEscHandler = (e) => { if (e.key === "Escape") closeModal(); };
    document.addEventListener("keydown", modalEscHandler);
    $$("[data-close]", modalRoot).forEach((el) => el.addEventListener("click", closeModal));
    if (onMount) onMount($("#modal-body"), $("#modal-foot"));
  }

  function closeModal() {
    modalRoot.classList.add("hidden");
    document.body.style.overflow = "";
    if (modalEscHandler) document.removeEventListener("keydown", modalEscHandler);
    modalEscHandler = null;
    $("#modal-body").innerHTML = "";
    $("#modal-foot").innerHTML = "";
  }

  function confirmModal({ title, message, confirmText = "Sil", danger = true, onConfirm }) {
    openModal({
      title,
      bodyHtml: `<p>${esc(message)}</p>`,
      footerHtml: `<button class="btn btn-ghost" data-close="1">Vazgeç</button>
                   <button class="btn ${danger ? "btn-danger" : "btn-primary"}" id="confirm-ok">${esc(confirmText)}</button>`,
      onMount: (_body, foot) => {
        $("#confirm-ok", foot).addEventListener("click", async (e) => {
          const btn = e.currentTarget;
          btn.disabled = true;
          try { await onConfirm(); closeModal(); }
          catch (err) { handleError(err); btn.disabled = false; }
        });
      }
    });
  }

  // ========== AUTH EKRANLARI ==========
  const AUTH_PANELS = ["login", "register", "verify", "forgot", "reset"];

  function showAuthPanel(name) {
    AUTH_PANELS.forEach((p) => $(`#${p}-form`).classList.toggle("hidden", p !== name));
    const qs = $("#guest-lock-msg");
    if (qs) qs.remove();
  }

  function setMsg(id, text, type = "error") {
    const el = $(`#${id}`); if (!el) return;
    el.textContent = text || "";
    el.className = "auth-msg" + (text ? " " + type : "");
  }

  function showAuth() {
    $("#app-view").classList.add("hidden");
    $("#auth-view").classList.remove("hidden");
    const hash = location.hash.replace("#", "") || "login";
    showAuthPanel(AUTH_PANELS.includes(hash) ? hash : "login");
    if (hash === "reset-password") showAuthPanel("reset");
    if (hash === "verify-email") showAuthPanel("verify");
  }

  function showApp() {
    $("#auth-view").classList.add("hidden");
    $("#app-view").classList.remove("hidden");
    updateShell();
  }

  function updateShell() {
    const u = state.user;
    const isAdmin = u && u.role === "Admin" && !state.isGuest;
    // Misafirde yazma butonları kilitli görünür
    const writeButtons = ["#add-transaction-btn", "#add-category-btn", "#add-asset-btn", "#quick-add-income", "#quick-add-expense"];
    writeButtons.forEach((s) => { const b = $(s); if (b) b.classList.toggle("locked", state.isGuest); });
    $("#user-name").textContent = state.isGuest ? "" : (u ? u.userName : "");
    $("#admin-btn").classList.toggle("hidden", !isAdmin);
    $("#guest-badge").classList.toggle("hidden", !state.isGuest);
    $("#guest-banner").classList.toggle("hidden", !state.isGuest);
    $("#logout-btn").textContent = state.isGuest ? "Çıkış" : "Çıkış";

    // Ayar ekranı yöneticide bütçe verisi içermez
    const settingsLink = $('.nav-link[data-page="settings"]');
    if (settingsLink) settingsLink.classList.toggle("hidden", isAdmin);
    // Yönetici bütçe verilerine erişemez; bu menüler yöneticide gizlenir.
    ["dashboard", "transactions", "categories", "assets"].forEach((p) => {
      const link = $(`.nav-link[data-page="${p}"]`);
      if (link) link.classList.toggle("hidden", isAdmin);
    });
  }

  async function afterAuthLogin(data) {
    store.access = data.accessToken;
    store.refresh = data.refreshToken;
    store.user = data.user;
    store.guest = false;
    state.user = data.user;
    state.isGuest = false;
    showApp();
    navigate("dashboard");
    if (data.user.role === "Admin") toast("Yönetici olarak giriş yaptın. Yönetim Paneli sağ üsttedir.", "success");
  }

  function enterGuest() {
    store.clearAuth();
    store.guest = true;
    state.user = null;
    state.isGuest = true;
    showApp();
    navigate("dashboard");
    toast("Misafir modundasın: yalnızca örnek verileri görebilirsin.", "info");
  }

  async function logout(silent = false) {
    const rt = store.refresh;
    if (rt && !state.isGuest) {
      try { await api.post("/api/auth/logout", { refreshToken: rt }, { auth: false }); } catch { /* yoksay */ }
    }
    store.clearAuth();
    store.guest = false;
    state.user = null;
    state.isGuest = false;
    location.hash = "";
    showAuth();
    if (!silent) toast("Çıkış yapıldı.", "success");
  }

  // ========== AUTH form olayları ==========
  function bindAuth() {
    // Giriş
    $("#login-form").addEventListener("submit", async (e) => {
      e.preventDefault();
      setMsg("login-msg", "");
      const btn = $("#login-form button[type=submit]");
      btn.disabled = true;
      try {
        const data = await api.post("/api/auth/login", {
          email: $("#login-email").value.trim(), password: $("#login-password").value
        }, { auth: false });
        await afterAuthLogin(data);
        $("#login-form").reset();
      } catch (err) {
        if (err.code === "email_not_verified") {
          state.pendingVerifyEmail = $("#login-email").value.trim();
          $("#verify-email").value = state.pendingVerifyEmail;
          setMsg("login-msg", "E-postanı doğrula. Doğrulama kodunu buradan tekrar gönderebilirsin.", "error");
          showAuthPanel("verify");
          toast("E-postanı doğrula.", "error");
        } else {
          setMsg("login-msg", err.message || "Giriş başarısız.", "error");
        }
      } finally { btn.disabled = false; }
    });

    // Kayıt
    $("#register-form").addEventListener("submit", async (e) => {
      e.preventDefault();
      setMsg("register-msg", "");
      const btn = $("#register-form button[type=submit]");
      btn.disabled = true;
      const email = $("#register-email").value.trim();
      try {
        const data = await api.post("/api/auth/register", {
          userName: $("#register-username").value.trim(),
          email,
          password: $("#register-password").value
        }, { auth: false });
        state.pendingVerifyEmail = email;
        $("#verify-email").value = email;
        const devBox = $("#dev-code-box");
        if (data.devVerificationCode) {
          devBox.classList.remove("hidden");
          devBox.innerHTML = `🧪 Geliştirme modu kodu: <code>${esc(data.devVerificationCode)}</code>`;
          $("#verify-code").value = data.devVerificationCode;
        } else { devBox.classList.add("hidden"); devBox.innerHTML = ""; }
        showAuthPanel("verify");
        toast(data.message || "Kayıt alındı. E-postana doğrulama kodu gönderildi.", "success");
        $("#register-form").reset();
      } catch (err) {
        setMsg("register-msg", err.message || "Kayıt başarısız.", "error");
      } finally { btn.disabled = false; }
    });

    // Doğrulama
    $("#verify-form").addEventListener("submit", async (e) => {
      e.preventDefault();
      setMsg("verify-msg", "");
      try {
        const data = await api.post("/api/auth/verify-email", {
          email: $("#verify-email").value.trim(), code: $("#verify-code").value.trim()
        }, { auth: false });
        setMsg("verify-msg", data.message, "success");
        toast("E-posta doğrulandı. Giriş yapabilirsin.", "success");
        setTimeout(() => { showAuthPanel("login"); $("#login-email").value = $("#verify-email").value.trim(); location.hash = "login"; }, 1200);
      } catch (err) { setMsg("verify-msg", err.message, "error"); }
    });

    $("#resend-verify-btn").addEventListener("click", async () => {
      const email = $("#verify-email").value.trim();
      if (!email) { setMsg("verify-msg", "Önce e-posta adresini yaz.", "error"); return; }
      try {
        const data = await api.post("/api/auth/resend-verification", { email }, { auth: false });
        const devBox = $("#dev-code-box");
        if (data.devVerificationCode) {
          devBox.classList.remove("hidden");
          devBox.innerHTML = `🧪 Geliştirme modu kodu: <code>${esc(data.devVerificationCode)}</code>`;
          $("#verify-code").value = data.devVerificationCode;
        }
        setMsg("verify-msg", data.message, "success");
      } catch (err) { setMsg("verify-msg", err.message, "error"); }
    });

    // Şifremi unuttum
    $("#forgot-form").addEventListener("submit", async (e) => {
      e.preventDefault();
      const email = $("#forgot-email").value.trim();
      try {
        const data = await api.post("/api/auth/forgot-password", { email }, { auth: false });
        setMsg("forgot-msg", data.message, "success");
        $("#reset-email").value = email;
        setTimeout(() => { showAuthPanel("reset"); location.hash = "reset"; }, 900);
      } catch (err) { setMsg("forgot-msg", err.message, "error"); }
    });

    // Şifre sıfırla
    $("#reset-form").addEventListener("submit", async (e) => {
      e.preventDefault();
      try {
        const data = await api.post("/api/auth/reset-password", {
          email: $("#reset-email").value.trim(),
          code: $("#reset-code").value.trim(),
          newPassword: $("#reset-password").value
        }, { auth: false });
        setMsg("reset-msg", data.message, "success");
        toast("Şifre güncellendi. Yeniden giriş yap.", "success");
        setTimeout(() => { showAuthPanel("login"); $("#login-email").value = $("#reset-email").value.trim(); location.hash = "login"; }, 1400);
      } catch (err) { setMsg("reset-msg", err.message, "error"); }
    });

    $("#guest-login-btn").addEventListener("click", enterGuest);

    // E-posta bağlantılarından gelen token'ı işle
    handleLinkTokens();
  }

  async function handleLinkTokens() {
    const params = new URLSearchParams(location.search);
    const verifyToken = params.get("token");
    const mode = location.hash.replace("#", "");

    if (mode === "verify-email" && verifyToken) {
      showAuthPanel("verify");
      try {
        const data = await api.get(`/api/auth/verify-email/link?token=${encodeURIComponent(verifyToken)}`, { auth: false });
        toast(data.message, "success");
      } catch (err) { toast(err.message, "error"); }
      history.replaceState(null, "", location.pathname + "#login");
      return;
    }

    if (mode === "reset-password" && verifyToken) {
      showAuthPanel("reset");
      openModal({
        title: "Yeni Şifre Belirle",
        bodyHtml: `
          <div class="field"><label>Yeni şifre</label><input type="password" id="link-new-pass" minlength="6" required></div>
          <div class="field"><label>Yeni şifre (tekrar)</label><input type="password" id="link-new-pass2" minlength="6" required></div>`,
        footerHtml: `<button class="btn btn-ghost" data-close="1">Vazgeç</button>
                     <button class="btn btn-primary" id="link-reset-ok">Şifremi Güncelle</button>`,
        onMount: (_b, foot) => {
          $("#link-reset-ok", foot).addEventListener("click", async () => {
            const p1 = $("#link-new-pass").value, p2 = $("#link-new-pass2").value;
            if (p1.length < 6) { toast("Şifre en az 6 karakter olmalı.", "error"); return; }
            if (p1 !== p2) { toast("Şifreler eşleşmiyor.", "error"); return; }
            try {
              const data = await api.post("/api/auth/reset-password/link", { token: verifyToken, newPassword: p1 }, { auth: false });
              closeModal();
              toast(data.message, "success");
              history.replaceState(null, "", location.pathname + "#login");
              showAuthPanel("login");
            } catch (err) { handleError(err); }
          });
        }
      });
    }
  }

  /* ==== BURADAN SONRASI: 2. BÖLÜM ==== */

  // ========== Navigasyon ==========
  const PAGES = ["dashboard", "transactions", "categories", "assets", "settings", "admin"];

  function navigate(page) {
    if (!PAGES.includes(page)) page = "dashboard";
    if (state.isGuest && page === "settings") page = "dashboard";
    if (state.isGuest && page === "admin") page = "dashboard";
    if (state.user && state.user.role === "Admin") {
      if (page === "settings") page = "dashboard";
      if (page === "dashboard") page = "admin";
    }
    state.page = page;
    $$(".page").forEach((p) => p.classList.add("hidden"));
    $(`#page-${page}`).classList.remove("hidden");
    $$(".nav-link").forEach((a) => a.classList.toggle("active", a.dataset.page === page));
    $("#main-nav").classList.remove("open");
    if (location.hash !== `#${page}`) history.replaceState(null, "", `#${page}`);
    window.scrollTo({ top: 0 });

    if (page === "dashboard") renderDashboard();
    else if (page === "transactions") loadTransactions();
    else if (page === "categories") loadCategories();
    else if (page === "assets") loadAssets();
    else if (page === "settings") loadSettings();
    else if (page === "admin") loadAdmin();
  }

  function bindShell() {
    $$(".nav-link").forEach((a) => a.addEventListener("click", (e) => { e.preventDefault(); navigate(a.dataset.page); }));
    $("#menu-toggle").addEventListener("click", () => $("#main-nav").classList.toggle("open"));
    $("#logout-btn").addEventListener("click", () => logout());
    $("#admin-btn").addEventListener("click", (e) => { e.preventDefault(); navigate("admin"); });
    $("#guest-register-btn").addEventListener("click", (e) => { e.preventDefault(); store.guest = false; state.isGuest = false; showAuth(); showAuthPanel("register"); location.hash = "register"; });

    // Ay seçicileri
    const monthSel = $("#month-select"), yearSel = $("#year-select");
    MONTHS.forEach((m, i) => monthSel.add(new Option(m, i + 1)));
    const now = new Date().getFullYear();
    for (let y = now + 1; y >= now - 5; y--) yearSel.add(new Option(y, y));
    monthSel.value = state.dashboard.month;
    yearSel.value = state.dashboard.year;

    const loadMonth = () => {
      state.dashboard.month = Number(monthSel.value);
      state.dashboard.year = Number(yearSel.value);
      renderDashboard();
    };
    monthSel.addEventListener("change", loadMonth);
    yearSel.addEventListener("change", loadMonth);
    $("#prev-month").addEventListener("click", () => shiftMonth(-1));
    $("#next-month").addEventListener("click", () => shiftMonth(1));

    // Hareket filtreleri
    $("#f-apply").addEventListener("click", () => { state.transactions.page = 1; loadTransactions(); });
    $("#f-clear").addEventListener("click", () => {
      ["#f-from", "#f-to", "#f-search"].forEach((s) => { $(s).value = ""; });
      $("#f-category").value = ""; $("#f-type").value = "";
      state.transactions.page = 1; state.transactions.filters = {}; loadTransactions();
    });
    $("#f-search").addEventListener("keydown", (e) => { if (e.key === "Enter") { e.preventDefault(); state.transactions.page = 1; loadTransactions(); } });

    // Hızlı ekle
    $("#quick-add-income").addEventListener("click", () => guardWrite(() => openTransactionModal(null, "Income")));
    $("#quick-add-expense").addEventListener("click", () => guardWrite(() => openTransactionModal(null, "Expense")));
    $("#add-transaction-btn").addEventListener("click", () => guardWrite(() => openTransactionModal(null, "Expense")));
    $("#add-category-btn").addEventListener("click", () => guardWrite(() => openCategoryModal(null)));
    $("#add-asset-btn").addEventListener("click", () => guardWrite(() => openAssetModal(null)));

    // Ayar formları
    bindSettings();
    bindAdmin();
  }

  /** Misafirse ekleme yazma butonları için uyarı gösterir; sunucu da engeller. */
  function guardWrite(fn) {
    if (state.isGuest) { toast("Bunun için kayıt olmalısın.", "info"); return; }
    if (state.user && state.user.role === "Admin") { toast("Yönetici hesabı bütçe verilerine erişemez.", "error"); return; }
    fn();
  }

  function shiftMonth(delta) {
    let { year, month } = state.dashboard;
    month += delta;
    if (month < 1) { month = 12; year--; }
    if (month > 12) { month = 1; year++; }
    state.dashboard = { year, month };
    $("#month-select").value = month;
    $("#year-select").value = year;
    renderDashboard();
  }

  // ========== ANA EKRAN ==========
  async function renderDashboard() {
    const { year, month } = state.dashboard;
    $("#dashboard-period").textContent = `${MONTHS[month - 1]} ${year} dönemi`;
    $("#stat-income").textContent = "—";
    $("#stat-expense").textContent = "—";
    $("#stat-balance").textContent = "—";
    $("#recent-list").innerHTML = `<div class="loading"><span class="spinner"></span>Yükleniyor...</div>`;

    try {
      const data = await api.get(`/api/transactions/summary?year=${year}&month=${month}`);
      $("#stat-income").textContent = money(data.totalIncome);
      $("#stat-expense").textContent = money(data.totalExpense);
      const bal = $("#stat-balance");
      bal.textContent = money(data.balance);
      bal.className = "stat-value " + (data.balance >= 0 ? "profit-text" : "loss-text");

      renderChart(data.expenseByCategory);
      renderRecent(data.recentTransactions);
    } catch (err) {
      $("#recent-list").innerHTML = emptyState("⚠️", "Veriler yüklenemedi", err.message);
    }
  }

  function renderChart(items) {
    const canvas = $("#category-chart");
    const empty = $("#chart-empty");
    if (state.chart) { state.chart.destroy(); state.chart = null; }

    if (!items || items.length === 0) {
      empty.classList.remove("hidden");
      canvas.classList.add("hidden");
      return;
    }
    empty.classList.add("hidden");
    canvas.classList.remove("hidden");

    if (typeof Chart === "undefined") {
      canvas.classList.add("hidden");
      empty.classList.remove("hidden");
      empty.textContent = "Grafik kütüphanesi yüklenemedi.";
      canvas.classList.add("hidden");
      return;
    }

    const palette = ["#2563eb", "#dc2626", "#16a34a", "#7c3aed", "#f59e0b", "#06b6d4", "#ec4899", "#84cc16", "#f43f5e", "#8b5cf6", "#0ea5e9", "#a3a3a3"];
    state.chart = new Chart(canvas, {
      type: "doughnut",
      data: {
        labels: items.map((i) => i.name),
        datasets: [{
          data: items.map((i) => i.total),
          backgroundColor: items.map((i, idx) => i.color || palette[idx % palette.length]),
          borderColor: cssVar("--surface"),
          borderWidth: 2
        }]
      },
      options: {
        responsive: true,
        maintainAspectRatio: false,
        cutout: "62%",
        plugins: {
          legend: { position: "right", labels: { color: cssVar("--text"), boxWidth: 12, font: { size: 11 } } },
          tooltip: { callbacks: { label: (ctx) => ` ${ctx.label}: ${money(ctx.parsed)}` } }
        }
      }
    });
  }

  function renderRecent(items) {
    const el = $("#recent-list");
    if (!items || items.length === 0) {
      el.innerHTML = emptyState("📭", "Henüz hareket yok", "Gelir veya gider ekleyerek başla.");
      return;
    }
    el.innerHTML = items.map((t) => transactionRow(t, true)).join("");
  }

  function transactionRow(t, compact) {
    const isIncome = t.type === "Income";
    const icon = t.categoryIcon || (isIncome ? "💰" : "🧾");
    const cat = t.categoryName || "Kategorisiz";
    return `<div class="item">
      <div class="item-icon" style="background:${esc(t.categoryColor || "var(--surface-2)")}22">${esc(icon)}</div>
      <div class="item-main">
        <div class="item-title">${esc(t.description || cat)}</div>
        <div class="item-sub">${esc(cat)} · ${dateFmt.format(parseDate(t.date))}</div>
      </div>
      <div class="item-amount ${isIncome ? "income-text" : "expense-text"}">${isIncome ? "+" : "−"}${money(t.amount)}</div>
      ${compact ? "" : `<div class="item-actions">
        <button class="link-btn" data-edit-tx="${t.id}" title="Düzenle">✏️</button>
        <button class="link-btn danger" data-del-tx="${t.id}" title="Sil">🗑️</button>
      </div>`}
    </div>`;
  }

  // ========== HAREKETLER ==========
  async function loadTransactions() {
    const el = $("#transactions-list");
    setLoading(el);
    try {
      const params = new URLSearchParams({ page: state.transactions.page, pageSize: state.transactions.pageSize });
      const from = $("#f-from").value, to = $("#f-to").value, cat = $("#f-category").value,
        type = $("#f-type").value, search = $("#f-search").value.trim();
      if (from) params.set("from", from);
      if (to) params.set("to", to);
      if (cat) params.set("categoryId", cat);
      if (type) params.set("type", type);
      if (search) params.set("search", search);
      state.transactions.filters = { from, to, cat, type, search };

      const data = await api.get(`/api/transactions?${params.toString()}`);
      await ensureCategories();
      fillCategoryFilter();


      if (data.items.length === 0) {
        el.innerHTML = emptyState("📭", "Hareket bulunamadı", "Filtreleri değiştir ya da yeni hareket ekle.");
      } else {
        el.innerHTML = data.items.map((t) => transactionRow(t, false)).join("");
        el.querySelectorAll("[data-edit-tx]").forEach((b) => b.addEventListener("click", () => {
          const tx = data.items.find((x) => x.id === b.dataset.editTx);
          guardWrite(() => openTransactionModal(tx, tx.type));
        }));
        el.querySelectorAll("[data-del-tx]").forEach((b) => b.addEventListener("click", () => {
          const tx = data.items.find((x) => x.id === b.dataset.delTx);
          guardWrite(() => confirmModal({
            title: "Hareketi sil",
            message: "Bu hareketi silmek istediğine emin misin? Bu işlem geri alınamaz.",
            onConfirm: async () => { await api.del(`/api/transactions/${tx.id}`); toast("Hareket silindi.", "success"); loadTransactions(); }
          }));
        }));
      }
      renderPagination($("#transactions-pagination"), data, (p) => { state.transactions.page = p; loadTransactions(); });
    } catch (err) {
      el.innerHTML = emptyState("⚠️", "Hareketler yüklenemedi", err.message);
    }
  }

  function fillCategoryFilter() {
    const sel = $("#f-category");
    const current = sel.value;
    sel.innerHTML = `<option value="">Tümü</option>` +
      state.categories.map((c) => `<option value="${c.id}">${esc(c.icon || "")} ${esc(c.name)}</option>`).join("");
    sel.value = current;
  }

  function renderPagination(container, data, onGo) {
    if (!data || data.totalPages <= 1) { container.innerHTML = ""; return; }
    let html = `<button class="page-btn" data-p="${data.page - 1}" ${data.page <= 1 ? "disabled" : ""}>‹</button>`;
    const total = data.totalPages;
    for (let i = 1; i <= total; i++) {
      if (total > 7 && i !== 1 && i !== total && Math.abs(i - data.page) > 1) {
        if (i === 2 || i === total - 1) html += `<span class="muted">…</span>`;
        continue;
      }
      html += `<button class="page-btn ${i === data.page ? "active" : ""}" data-p="${i}">${i}</button>`;
    }
    html += `<button class="page-btn" data-p="${data.page + 1}" ${data.page >= total ? "disabled" : ""}>›</button>`;
    container.innerHTML = html;
    container.querySelectorAll("[data-p]").forEach((b) => b.addEventListener("click", () => {
      if (b.disabled) return; onGo(Number(b.dataset.p));
    }));
  }

  async function ensureCategories(force = false) {
    if (state.categories.length && !force) return state.categories;
    try { state.categories = await api.get("/api/categories"); } catch { state.categories = []; }
    return state.categories;
  }

  function openTransactionModal(tx, defaultType = "Expense") {
    const editing = !!tx;
    const type = tx ? tx.type : defaultType;
    const catOptions = `<option value="">Kategorisiz</option>` +
      state.categories.map((c) => `<option value="${c.id}" ${tx && tx.categoryId === c.id ? "selected" : ""}>${esc(c.icon || "")} ${esc(c.name)}</option>`).join("");

    openModal({
      title: editing ? "Hareketi Düzenle" : "Yeni Hareket",
      bodyHtml: `
        <div class="field"><label>Tür</label>
          <div class="type-toggle" id="tx-type">
            <button type="button" data-type="Income" class="${type === "Income" ? "active" : ""}">Gelir</button>
            <button type="button" data-type="Expense" class="${type === "Expense" ? "active" : ""}">Gider</button>
          </div>
        </div>
        <div class="field"><label>Tutar (₺)</label><input type="number" id="tx-amount" min="0.01" step="0.01" value="${tx ? tx.amount : ""}" placeholder="0,00" required></div>
        <div class="field"><label>Tarih</label><input type="date" id="tx-date" value="${tx ? tx.date : todayStr()}" required></div>
        <div class="field"><label>Kategori</label><select id="tx-category">${catOptions}</select></div>
        <div class="field"><label>Açıklama</label><input type="text" id="tx-desc" maxlength="500" value="${tx ? esc(tx.description || "") : ""}" placeholder="Örn. market alışverişi"></div>`,
      footerHtml: `<button class="btn btn-ghost" data-close="1">Vazgeç</button>
                   <button class="btn btn-primary" id="tx-save">${editing ? "Kaydet" : "Ekle"}</button>`,
      onMount: () => {
        let selectedType = type;
        $$("#tx-type button").forEach((b) => b.addEventListener("click", () => {
          selectedType = b.dataset.type;
          $$("#tx-type button").forEach((x) => x.classList.toggle("active", x === b));
        }));
        $("#tx-save").addEventListener("click", async (e) => {
          const amount = Number(String($("#tx-amount").value).replace(",", "."));
          const date = $("#tx-date").value;
          if (!amount || amount <= 0) { toast("Geçerli bir tutar gir.", "error"); return; }
          if (!date) { toast("Tarih seç.", "error"); return; }
          const body = {
            amount, type: selectedType, date,
            description: $("#tx-desc").value.trim() || null,
            categoryId: $("#tx-category").value || null
          };
          e.currentTarget.disabled = true;
          try {
            if (editing) await api.put(`/api/transactions/${tx.id}`, body);
            else await api.post("/api/transactions", body);
            closeModal();
            toast(editing ? "Hareket güncellendi." : "Hareket eklendi.", "success");
            refreshCurrentPage();
          } catch (err) { handleError(err); e.currentTarget.disabled = false; }
        });
        $("#tx-amount").focus();
      }
    });
  }

  function refreshCurrentPage() {
    if (state.page === "dashboard") renderDashboard();
    else if (state.page === "transactions") loadTransactions();
    else if (state.page === "categories") loadCategories();
    else if (state.page === "assets") loadAssets();
  }

  /* ==== BURADAN SONRASI: 3. BÖLÜM ==== */

  // ========== KATEGORİLER ==========
  async function loadCategories() {
    const el = $("#categories-list");
    setLoading(el);
    try {
      const items = await api.get("/api/categories");
      state.categories = items;
      fillCategoryFilter();
      if (items.length === 0) {
        el.innerHTML = emptyState("🏷️", "Henüz kategori yok", "Yeni kategori ekleyerek hareketlerini düzenle.");
        return;
      }
      el.innerHTML = items.map((c) => `
        <div class="item">
          <div class="item-icon" style="background:${esc(c.color || "var(--surface-2)")}22">${esc(c.icon || "🏷️")}</div>
          <div class="item-main">
            <div class="item-title">${esc(c.name)}</div>
            <div class="item-sub">${c.transactionCount} hareket</div>
          </div>
          <div class="item-actions">
            <button class="link-btn" data-edit-cat="${c.id}">✏️</button>
            <button class="link-btn danger" data-del-cat="${c.id}">🗑️</button>
          </div>
        </div>`).join("");

      el.querySelectorAll("[data-edit-cat]").forEach((b) => b.addEventListener("click", () => {
        guardWrite(() => openCategoryModal(items.find((x) => x.id === b.dataset.editCat)));
      }));
      el.querySelectorAll("[data-del-cat]").forEach((b) => b.addEventListener("click", () => {
        const cat = items.find((x) => x.id === b.dataset.delCat);
        guardWrite(() => confirmModal({
          title: "Kategoriyi sil",
          message: `"${cat.name}" kategorisi silinsin mi? Bu kategorideki hareketler silinmez, "Kategorisiz" olarak kalır.`,
          onConfirm: async () => { await api.del(`/api/categories/${cat.id}`); toast("Kategori silindi.", "success"); loadCategories(); }
        }));
      }));
    } catch (err) {
      el.innerHTML = emptyState("⚠️", "Kategoriler yüklenemedi", err.message);
    }
  }

  function openCategoryModal(cat) {
    const editing = !!cat;
    const colors = ["#2563eb", "#dc2626", "#16a34a", "#7c3aed", "#f59e0b", "#06b6d4", "#ec4899", "#84cc16", "#64748b", "#eab308"];
    openModal({
      title: editing ? "Kategoriyi Düzenle" : "Yeni Kategori",
      bodyHtml: `
        <div class="field"><label>Kategori adı</label><input type="text" id="cat-name" maxlength="64" value="${cat ? esc(cat.name) : ""}" required></div>
        <div class="field"><label>Simge (emoji)</label><input type="text" id="cat-icon" maxlength="8" value="${cat ? esc(cat.icon || "") : "🏷️"}"></div>
        <div class="field"><label>Renk</label>
          <div class="swatches" id="cat-colors">
            ${colors.map((c) => `<button type="button" class="swatch" data-color="${c}" style="background:${c}"></button>`).join("")}
          </div>
        </div>`,
      footerHtml: `<button class="btn btn-ghost" data-close="1">Vazgeç</button>
                   <button class="btn btn-primary" id="cat-save">${editing ? "Kaydet" : "Ekle"}</button>`,
      onMount: () => {
        let selected = cat?.color || colors[0];
        const mark = () => $$("#cat-colors .swatch").forEach((s) => s.classList.toggle("selected", s.dataset.color === selected));
        $$("#cat-colors .swatch").forEach((s) => s.addEventListener("click", () => { selected = s.dataset.color; mark(); }));
        mark();
        $("#cat-save").addEventListener("click", async (e) => {
          const name = $("#cat-name").value.trim();
          if (!name) { toast("Kategori adı zorunlu.", "error"); return; }
          const body = { name, icon: $("#cat-icon").value.trim() || null, color: selected };
          e.currentTarget.disabled = true;
          try {
            if (editing) await api.put(`/api/categories/${cat.id}`, body);
            else await api.post("/api/categories", body);
            closeModal(); await ensureCategories(true); loadCategories();
            toast(editing ? "Kategori güncellendi." : "Kategori eklendi.", "success");
          } catch (err) { handleError(err); e.currentTarget.disabled = false; }
        });
        $("#cat-name").focus();
      }
    });
  }

  // ========== BİRİKİMLER ==========
  async function loadAssets() {
    const el = $("#assets-list");
    setLoading(el);
    ["#asset-total-cost", "#asset-total-value", "#asset-total-profit"].forEach((s) => { $(s).textContent = "—"; });
    try {
      const data = await api.get("/api/assets");
      state.assetTypes = data.types;

      $("#asset-total-cost").textContent = money(data.totalCost);
      $("#asset-total-value").textContent = money(data.totalCurrentValue);
      const p = $("#asset-total-profit");
      p.textContent = money(data.totalProfitLoss);
      p.className = "stat-value " + (data.totalProfitLoss >= 0 ? "profit-text" : "loss-text");

      const info = $("#assets-price-info");
      if (data.priceMessage) {
        info.textContent = data.priceMessage + " — alış fiyatları gösteriliyor.";
        info.classList.add("expense-text");
      } else {
        const at = data.fetchedAt ? new Date(data.fetchedAt) : null;
        info.textContent = "Güncel fiyatlar" + (at ? ` · ${at.toLocaleString("tr-TR")}` : "");
        info.classList.remove("expense-text");
      }

      if (!data.assets.length) {
        el.innerHTML = emptyState("🪙", "Henüz birikim yok", "Altın veya döviz birikimini ekle.");
        return;
      }

      el.innerHTML = data.assets.map((a) => {
        const pl = a.profitLoss;
        const cls = pl >= 0 ? "profit-text" : "loss-text";
        const unit = a.priceAvailable ? money(a.currentUnitPrice) : "—";
        return `<div class="item">
          <div class="item-icon">${a.assetType.startsWith("GOLD") ? "🪙" : "💵"}</div>
          <div class="item-main">
            <div class="item-title">${num(a.quantity)} ${esc(a.assetName)}</div>
            <div class="item-sub">Alış: ${money(a.purchasePrice)} · ${dateFmt.format(parseDate(a.purchaseDate))} · Güncel birim: ${unit}${a.priceAvailable ? "" : " (güncel fiyat yok)"}</div>
          </div>
          <div class="items-col">
            <div class="item-amount">${money(a.currentTotalValue)}</div>
            <div class="item-sub ${cls}">${pl >= 0 ? "+" : ""}${money(pl)} (${a.profitLossPercent >= 0 ? "+" : ""}${num(a.profitLossPercent)}%)</div>
          </div>
          <div class="item-actions">
            <button class="link-btn" data-edit-asset="${a.id}">✏️</button>
            <button class="link-btn danger" data-del-asset="${a.id}">🗑️</button>
          </div>
        </div>`;
      }).join("");

      el.querySelectorAll("[data-edit-asset]").forEach((b) => b.addEventListener("click", () => {
        guardWrite(() => openAssetModal(data.assets.find((x) => x.id === b.dataset.editAsset), data.types));
      }));
      el.querySelectorAll("[data-del-asset]").forEach((b) => b.addEventListener("click", () => {
        const a = data.assets.find((x) => x.id === b.dataset.delAsset);
        guardWrite(() => confirmModal({
          title: "Birikimi sil",
          message: "Bu birikimi silmek istediğine emin misin?",
          onConfirm: async () => { await api.del(`/api/assets/${a.id}`); toast("Birikim silindi.", "success"); loadAssets(); }
        }));
      }));
    } catch (err) {
      el.innerHTML = emptyState("⚠️", "Birikimler yüklenemedi", err.message);
    }
  }

  function openAssetModal(asset, types) {
    const editing = !!asset;
    const list = types || state.assetTypes || [];
    const options = list.map((t) => `<option value="${t.code}" ${asset && asset.assetType === t.code ? "selected" : ""}>${esc(t.name)}</option>`).join("");
    openModal({
      title: editing ? "Birikimi Düzenle" : "Yeni Birikim",
      bodyHtml: `
        <div class="field"><label>Tür</label><select id="as-type">${options}</select></div>
        <div class="field"><label>Miktar</label><input type="number" id="as-qty" min="0.0001" step="0.0001" value="${asset ? asset.quantity : ""}" required></div>
        <div class="field"><label>Alış fiyatı (1 birim için, ₺)</label><input type="number" id="as-price" min="0.01" step="0.01" value="${asset ? asset.purchasePrice : ""}" required></div>
        <div class="field"><label>Alış tarihi</label><input type="date" id="as-date" value="${asset ? asset.purchaseDate : todayStr()}" required></div>
        <div class="field"><label>Not (opsiyonel)</label><input type="text" id="as-note" maxlength="250" value="${asset ? esc(asset.note || "") : ""}"></div>`,
      footerHtml: `<button class="btn btn-ghost" data-close="1">Vazgeç</button>
                   <button class="btn btn-primary" id="as-save">${editing ? "Kaydet" : "Ekle"}</button>`,
      onMount: () => {
        $("#as-save").addEventListener("click", async (e) => {
          const qty = Number(String($("#as-qty").value).replace(",", "."));
          const price = Number(String($("#as-price").value).replace(",", "."));
          const date = $("#as-date").value;
          if (!qty || qty <= 0) { toast("Geçerli bir miktar gir.", "error"); return; }
          if (!price || price <= 0) { toast("Geçerli bir alış fiyatı gir.", "error"); return; }
          if (!date) { toast("Alış tarihi seç.", "error"); return; }
          const body = { assetType: $("#as-type").value, quantity: qty, purchasePrice: price, purchaseDate: date, note: $("#as-note").value.trim() || null };
          e.currentTarget.disabled = true;
          try {
            if (editing) await api.put(`/api/assets/${asset.id}`, body);
            else await api.post("/api/assets", body);
            closeModal(); toast(editing ? "Birikim güncellendi." : "Birikim eklendi.", "success"); loadAssets();
          } catch (err) { handleError(err); e.currentTarget.disabled = false; }
        });
        $("#as-qty").focus();
      }
    });
  }

  // ========== HESAP AYARLARI ==========
  async function loadSettings() {
    try {
      const me = await api.get("/api/auth/me");
      state.user = me; store.user = me;
      $("#settings-username").textContent = me.userName;
      $("#settings-email").textContent = me.email;
      $("#settings-role").textContent = me.role === "Admin" ? "Yönetici" : "Kullanıcı";
      $("#settings-created").textContent = dateFmt.format(new Date(me.createdAt));
      $("#new-username").value = me.userName;
    } catch (err) { handleError(err); }
  }

  function bindSettings() {
    $("#username-form").addEventListener("submit", async (e) => {
      e.preventDefault();
      try {
        const u = await api.put("/api/auth/me/username", { newUserName: $("#new-username").value.trim() });
        state.user = u; store.user = u; updateShell();
        toast("Kullanıcı adı güncellendi.", "success");
        loadSettings();
      } catch (err) { handleError(err); }
    });

    $("#password-form").addEventListener("submit", async (e) => {
      e.preventDefault();
      const p1 = $("#new-password").value, p2 = $("#new-password2").value;
      if (p1 !== p2) { toast("Yeni şifreler eşleşmiyor.", "error"); return; }
      try {
        const data = await api.put("/api/auth/me/password", { currentPassword: $("#cur-password").value, newPassword: p1 });
        toast(data.message, "success");
        $("#password-form").reset();
        setTimeout(() => logout(true), 1200);
      } catch (err) { handleError(err); }
    });

    $("#delete-account-form").addEventListener("submit", (e) => {
      e.preventDefault();
      const password = $("#delete-password").value;
      if (!password) { toast("Onay için şifreni gir.", "error"); return; }
      confirmModal({
        title: "Hesabı sil",
        message: "Hesabın ve tüm bütçe verilerin kalıcı olarak silinecek. Bu işlem geri alınamaz. Devam edilsin mi?",
        confirmText: "Hesabımı sil",
        onConfirm: async () => {
          await api.post("/api/auth/me/delete", { password });
          toast("Hesabınız ve tüm verileriniz silindi.", "success");
          setTimeout(() => logout(true), 600);
        }
      });
    });
  }

  /* ==== BURADAN SONRASI: 4. BÖLÜM ==== */

  // ========== YÖNETİM PANELİ ==========
  async function loadAdmin() {
    if (!state.user || state.user.role !== "Admin" || state.isGuest) { navigate("dashboard"); return; }
    $$(".tab").forEach((t) => t.classList.toggle("active", t.dataset.tab === state.admin.tab));
    $("#admin-tab-users").classList.toggle("hidden", state.admin.tab !== "users");
    $("#admin-tab-template").classList.toggle("hidden", state.admin.tab !== "template");
    if (state.admin.tab === "users") await loadAdminUsers();
    else await loadAdminTemplates();
  }

  function bindAdmin() {
    $$(".tab").forEach((t) => t.addEventListener("click", () => { state.admin.tab = t.dataset.tab; loadAdmin(); }));
    $("#admin-search").addEventListener("keydown", (e) => { if (e.key === "Enter") { state.admin.search = $("#admin-search").value.trim(); state.admin.page = 1; loadAdminUsers(); } });
    $("#admin-add-user").addEventListener("click", () => openAdminUserModal(null));
    $("#admin-add-template").addEventListener("click", () => openTemplateModal(null));
  }

  async function loadAdminUsers() {
    const el = $("#admin-users-list");
    setLoading(el);
    try {
      const params = new URLSearchParams({ page: state.admin.page, pageSize: state.admin.pageSize });
      if (state.admin.search) params.set("search", state.admin.search);
      const data = await api.get(`/api/admin/users?${params.toString()}`);
      state.admin.users = data.items;

      if (!data.items.length) { el.innerHTML = emptyState("👥", "Kullanıcı bulunamadı"); return; }

      el.innerHTML = data.items.map((u) => `
        <div class="item">
          <div class="item-icon">${u.role === "Admin" ? "🛡️" : "👤"}</div>
          <div class="item-main">
            <div class="item-title">${esc(u.userName)} ${u.role === "Admin" ? '<span class="badge badge-admin">Admin</span>' : ""}</div>
            <div class="item-sub">${esc(u.email)} · ${dateFmt.format(new Date(u.createdAt))}</div>
          </div>
          <span class="badge ${u.isActive ? "badge-on" : "badge-off"}">${u.isActive ? "Aktif" : "Pasif"}</span>
          <div class="item-actions">
            <button class="link-btn" data-edit-user="${u.id}">✏️</button>
            <button class="link-btn" data-reset-user="${u.id}">🔑</button>
            <button class="link-btn danger" data-del-user="${u.id}">🗑️</button>
          </div>
        </div>`).join("");

      el.querySelectorAll("[data-edit-user]").forEach((b) => b.addEventListener("click", () => openAdminUserModal(data.items.find((x) => x.id === b.dataset.editUser))));
      el.querySelectorAll("[data-reset-user]").forEach((b) => b.addEventListener("click", () => openResetPasswordModal(data.items.find((x) => x.id === b.dataset.resetUser))));
      el.querySelectorAll("[data-del-user]").forEach((b) => b.addEventListener("click", () => {
        const u = data.items.find((x) => x.id === b.dataset.delUser);
        confirmModal({
          title: "Kullanıcıyı sil",
          message: `"${u.userName}" kullanıcısı ve tüm verileri kalıcı olarak silinsin mi?`,
          onConfirm: async () => { await api.del(`/api/admin/users/${u.id}`); toast("Kullanıcı silindi.", "success"); loadAdminUsers(); }
        });
      }));

      renderPagination($("#admin-users-pagination"), data, (p) => { state.admin.page = p; loadAdminUsers(); });
    } catch (err) {
      el.innerHTML = emptyState("⚠️", "Kullanıcılar yüklenemedi", err.message);
    }
  }

  function openAdminUserModal(user) {
    const editing = !!user;
    openModal({
      title: editing ? "Kullanıcıyı Düzenle" : "Yeni Kullanıcı",
      bodyHtml: `
        <div class="field"><label>Kullanıcı adı</label><input type="text" id="au-name" maxlength="32" value="${user ? esc(user.userName) : ""}" required></div>
        <div class="field"><label>E-posta</label><input type="email" id="au-email" value="${user ? esc(user.email) : ""}" required></div>
        ${editing ? "" : `<div class="field"><label>Şifre</label><input type="password" id="au-pass" minlength="6" required placeholder="En az 6 karakter"></div>`}
        <div class="field"><label>Rol</label>
          <select id="au-role">
            <option value="User" ${user && user.role === "User" ? "selected" : ""}>Kullanıcı</option>
            <option value="Admin" ${user && user.role === "Admin" ? "selected" : ""}>Admin</option>
          </select>
        </div>
        <div class="field"><label>Aktif</label>
          <select id="au-active">
            <option value="true" ${!user || user.isActive ? "selected" : ""}>Aktif</option>
            <option value="false" ${user && !user.isActive ? "selected" : ""}>Pasif</option>
          </select>
        </div>
        ${editing ? "" : `<p class="hint">Admin tarafından eklenen kullanıcılar doğrulanmış sayılır ve hazır kategoriler atanır.</p>`}`,
      footerHtml: `<button class="btn btn-ghost" data-close="1">Vazgeç</button>
                   <button class="btn btn-primary" id="au-save">${editing ? "Kaydet" : "Ekle"}</button>`,
      onMount: () => {
        $("#au-save").addEventListener("click", async (e) => {
          const body = {
            userName: $("#au-name").value.trim(),
            email: $("#au-email").value.trim(),
            role: $("#au-role").value,
            isActive: $("#au-active").value === "true"
          };
          if (!editing) body.password = $("#au-pass").value;
          e.currentTarget.disabled = true;
          try {
            if (editing) await api.put(`/api/admin/users/${user.id}`, body);
            else await api.post("/api/admin/users", body);
            closeModal(); toast(editing ? "Kullanıcı güncellendi." : "Kullanıcı eklendi.", "success"); loadAdminUsers();
          } catch (err) { handleError(err); e.currentTarget.disabled = false; }
        });
      }
    });
  }

  function openResetPasswordModal(user) {
    openModal({
      title: "Şifre Sıfırla",
      bodyHtml: `<p class="muted">${esc(user.userName)} kullanıcısı için yeni bir şifre belirle. Kullanıcının açık oturumları kapatılır.</p>
        <div class="field"><label>Yeni şifre</label><input type="password" id="rp-pass" minlength="6" required></div>`,
      footerHtml: `<button class="btn btn-ghost" data-close="1">Vazgeç</button>
                   <button class="btn btn-primary" id="rp-save">Sıfırla</button>`,
      onMount: () => {
        $("#rp-save").addEventListener("click", async (e) => {
          e.currentTarget.disabled = true;
          try {
            const data = await api.post(`/api/admin/users/${user.id}/reset-password`, { newPassword: $("#rp-pass").value });
            closeModal(); toast(data.message, "success");
          } catch (err) { handleError(err); e.currentTarget.disabled = false; }
        });
      }
    });
  }

  async function loadAdminTemplates() {
    const el = $("#admin-template-list");
    setLoading(el);
    try {
      const items = await api.get("/api/admin/template-categories");
      state.admin.templates = items;
      if (!items.length) { el.innerHTML = emptyState("🏷️", "Hazır kategori yok"); return; }
      el.innerHTML = items.map((c) => `
        <div class="item">
          <div class="item-icon" style="background:${esc(c.color || "var(--surface-2)")}22">${esc(c.icon || "🏷️")}</div>
          <div class="item-main"><div class="item-title">${esc(c.name)}</div></div>
          <div class="item-actions">
            <button class="link-btn" data-edit-tpl="${c.id}">✏️</button>
            <button class="link-btn danger" data-del-tpl="${c.id}">🗑️</button>
          </div>
        </div>`).join("");
      el.querySelectorAll("[data-edit-tpl]").forEach((b) => b.addEventListener("click", () => openTemplateModal(items.find((x) => x.id === b.dataset.editTpl))));
      el.querySelectorAll("[data-del-tpl]").forEach((b) => b.addEventListener("click", () => {
        const c = items.find((x) => x.id === b.dataset.delTpl);
        confirmModal({
          title: "Hazır kategoriyi sil",
          message: `"${c.name}" hazır kategorisi silinsin mi? Bu değişiklik yalnızca yeni kayıt olan kullanıcıları etkiler.`,
          onConfirm: async () => { await api.del(`/api/admin/template-categories/${c.id}`); toast("Hazır kategori silindi.", "success"); loadAdminTemplates(); }
        });
      }));
    } catch (err) {
      el.innerHTML = emptyState("⚠️", "Hazır kategoriler yüklenemedi", err.message);
    }
  }

  function openTemplateModal(cat) {
    const editing = !!cat;
    const colors = ["#2563eb", "#dc2626", "#16a34a", "#7c3aed", "#f59e0b", "#06b6d4", "#ec4899", "#84cc16", "#64748b", "#eab308"];
    openModal({
      title: editing ? "Hazır Kategoriyi Düzenle" : "Hazır Kategori Ekle",
      bodyHtml: `
        <div class="notice">ℹ️ Bu değişiklik yalnızca yeni kayıt olanlara uygulanır.</div>
        <div class="field mt"><label>Kategori adı</label><input type="text" id="tpl-name" maxlength="64" value="${cat ? esc(cat.name) : ""}" required></div>
        <div class="field"><label>Simge (emoji)</label><input type="text" id="tpl-icon" maxlength="8" value="${cat ? esc(cat.icon || "") : "🏷️"}"></div>
        <div class="field"><label>Renk</label>
          <div class="swatches" id="tpl-colors">${colors.map((c) => `<button type="button" class="swatch" data-color="${c}" style="background:${c}"></button>`).join("")}</div>
        </div>`,
      footerHtml: `<button class="btn btn-ghost" data-close="1">Vazgeç</button>
                   <button class="btn btn-primary" id="tpl-save">${editing ? "Kaydet" : "Ekle"}</button>`,
      onMount: () => {
        let selected = cat?.color || colors[0];
        const mark = () => $$("#tpl-colors .swatch").forEach((s) => s.classList.toggle("selected", s.dataset.color === selected));
        $$("#tpl-colors .swatch").forEach((s) => s.addEventListener("click", () => { selected = s.dataset.color; mark(); }));
        mark();
        $("#tpl-save").addEventListener("click", async (e) => {
          const name = $("#tpl-name").value.trim();
          if (!name) { toast("Kategori adı zorunlu.", "error"); return; }
          e.currentTarget.disabled = true;
          try {
            const body = { name, icon: $("#tpl-icon").value.trim() || null, color: selected };
            if (editing) await api.put(`/api/admin/template-categories/${cat.id}`, body);
            else await api.post("/api/admin/template-categories", body);
            closeModal(); toast(editing ? "Hazır kategori güncellendi." : "Hazır kategori eklendi.", "success"); loadAdminTemplates();
          } catch (err) { handleError(err); e.currentTarget.disabled = false; }
        });
      }
    });
  }

  // ========== BAŞLATMA ==========
  async function boot() {
    initTheme();
    bindAuth();
    bindShell();

    const hash = location.hash.replace("#", "");
    // Misafir modu ve oturum geri yükleme
    if (store.access) {
      state.user = store.user;
      state.isGuest = false;
      showApp();
      try {
        const me = await api.get("/api/auth/me");
        state.user = me; store.user = me; updateShell();
        if (me.role === "Admin") navigate("admin");
        else navigate(PAGES.includes(hash) && hash !== "settings" ? hash : "dashboard");
      } catch (err) {
        if (err.status === 401) { store.clearAuth(); state.user = null; showAuth(); }
        else { navigate("dashboard"); }
      }
      return;
    }

    if (store.guest) {
      state.isGuest = true;
      state.user = null;
      showApp();
      navigate(PAGES.includes(hash) && hash !== "settings" && hash !== "admin" ? hash : "dashboard");
      return;
    }

    showAuth();
    if (hash === "register") showAuthPanel("register");
    else if (hash === "forgot") showAuthPanel("forgot");
    else if (hash === "verify-email") showAuthPanel("verify");
    else if (hash === "reset-password") showAuthPanel("reset");
    else if (hash === "login") showAuthPanel("login");
  }

  window.addEventListener("hashchange", () => {
    const hash = location.hash.replace("#", "");
    if (!store.access && !store.guest) {
      if (AUTH_PANELS.includes(hash) || hash === "reset-password" || hash === "verify-email") {
        if (!$("#auth-view").classList.contains("hidden")) showAuthPanel(hash === "reset-password" ? "reset" : hash === "verify-email" ? "verify" : hash);
      }
      return;
    }
    if (PAGES.includes(hash)) navigate(hash);
  });

  document.addEventListener("DOMContentLoaded", boot);
})();
