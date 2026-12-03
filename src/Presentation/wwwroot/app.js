const defaultCategories = [
  { id: "demo-market", name: "Market", kind: "expense" },
  { id: "demo-home", name: "Kira ve ev", kind: "expense" },
  { id: "demo-bills", name: "Faturalar", kind: "expense" },
  { id: "demo-transport", name: "Ulaşım", kind: "expense" },
  { id: "demo-food", name: "Restoran ve kafe", kind: "expense" },
  { id: "demo-health", name: "Sağlık", kind: "expense" },
  { id: "demo-income", name: "Maaş", kind: "income" },
  { id: "demo-other", name: "Diğer", kind: "expense" }
];
const sectionNames = {
  overview: "Genel bakış",
  transactions: "Hareketler",
  budgets: "Bütçeler",
  categories: "Kategoriler",
  goals: "Hedeflerim",
  reports: "Raporlar",
  admin: "Yönetici alanı",
  settings: "Tema"
};
const dialog = document.querySelector("#transactionDialog");
const categoryDialog = document.querySelector("#categoryDialog");
const toast = document.querySelector("#toast");
const authScreen = document.querySelector("#authScreen");
const appShell = document.querySelector("#appShell");
const amountFormatters = new Map();
let categories = [...defaultCategories];
let transactions = [];
let budgets = [];
let goals = [];
let accounts = [];
let pendingRecurring = [];
let currentUser = null;
let previewMode = false;
let csrfToken = "";
let csrfTokenPromise = null;
let refreshPromise = null;
let authActionInProgress = false;
let authSessionVersion = 0;
let activeEntryType = "expense";
let toastTimer;
let goldOptions = [
  { key: "gram", name: "Gram altın" },
  { key: "quarter", name: "Çeyrek altın" },
  { key: "half", name: "Yarım altın" },
  { key: "full", name: "Tam altın" }
];

function showToast(message) {
  toast.textContent = message;
  toast.classList.add("visible");
  clearTimeout(toastTimer);
  toastTimer = setTimeout(() => toast.classList.remove("visible"), 3200);
}

function showAuthMessage(message, isError = false) {
  const box = document.querySelector("#authMessage");
  box.textContent = message;
  box.classList.toggle("error", isError);
  box.hidden = !message;
}

function setAuthMode(mode) {
  const forms = {
    login: "#loginForm",
    register: "#registerForm",
    verify: "#verifyForm",
    forgot: "#forgotForm",
    reset: "#resetForm"
  };
  Object.entries(forms).forEach(([name, selector]) => {
    document.querySelector(selector).hidden = name !== mode;
  });
  const titles = {
    login: ["Hesabına giriş yap", "Bütçeni güvenle takip etmeye devam et."],
    register: ["Hesap oluştur", "Kendi bütçeni düzenlemeye başla."],
    verify: ["E-postanı doğrula", "Doğrulamadan sonra hesabına giriş yapabilirsin."],
    forgot: ["Şifreni yenile", "Şifre yenileme bağlantısını e-postana gönderelim."],
    reset: ["Yeni şifre belirle", "Yeni şifrenle giriş yapabilirsin."]
  };
  document.querySelector("#authTitle").textContent = titles[mode][0];
  document.querySelector(".auth-description").textContent = titles[mode][1];
  showAuthMessage("");
}

function navigateTo(viewName) {
  if (!sectionNames[viewName]) return;
  if (viewName === "admin" && currentUser?.role !== "Admin") return;
  document.querySelectorAll(".view").forEach((view) => view.classList.toggle("active", view.id === `view-${viewName}`));
  document.querySelectorAll("[data-view-link]").forEach((link) => {
    link.classList.toggle("active", link.dataset.viewLink === viewName);
  });
  document.querySelector("#sidebar").classList.remove("open");
  document.querySelector("#menuToggle").setAttribute("aria-expanded", "false");
  document.querySelector("#menuToggle").setAttribute("aria-label", "Menüyü aç");
  document.querySelector("#sidebarBackdrop").hidden = true;
  document.querySelector("#adminAreaButton").textContent = viewName === "admin" ? "Bütçeme dön" : "Yönetim paneli";
  if (currentUser?.role === "Admin" && viewName === "admin") loadAdminSummary();
  window.scrollTo({ top: 0, behavior: "smooth" });
  if (viewName === "reports" && ["User", "Admin"].includes(currentUser?.role)) loadMonthlyReport();
}

function apiError(response, payload) {
  const error = new Error(payload?.message || payload?.title || "İstek tamamlanamadı.");
  error.status = response.status;
  error.code = payload?.error;
  return error;
}

async function fetchCsrfToken() {
  if (csrfTokenPromise) return csrfTokenPromise;
  csrfTokenPromise = (async () => {
    const response = await fetch("/api/auth/csrf", { credentials: "same-origin" });
    if (!response.ok) throw new Error("Güvenlik anahtarı alınamadı.");
    const result = await response.json();
    csrfToken = result.token;
  })().finally(() => {
    csrfTokenPromise = null;
  });
  return csrfTokenPromise;
}

async function apiRequest(path, options = {}, canRefresh = true, canRetryCsrf = true) {
  const requestSessionVersion = authSessionVersion;
  const method = (options.method || "GET").toUpperCase();
  const headers = new Headers(options.headers || {});
  let body = options.body;
  if (body && typeof body !== "string") {
    headers.set("Content-Type", "application/json");
    body = JSON.stringify(body);
  }
  if (!["GET", "HEAD", "OPTIONS"].includes(method)) {
    if (!csrfToken) await fetchCsrfToken();
    headers.set("X-CSRF-TOKEN", csrfToken);
  }

  const response = await fetch(`/api${path}`, {
    ...options,
    method,
    body,
    headers,
    credentials: "same-origin"
  });
  const payload = response.status === 204 ? null : await response.json().catch(() => null);

  if (response.status === 400 && payload?.error === "csrf_validation_failed" && canRetryCsrf) {
    await fetchCsrfToken();
    return apiRequest(path, options, canRefresh, false);
  }
  if (response.status === 401 && canRefresh && !path.startsWith("/auth/")) {
    try {
      if (requestSessionVersion === authSessionVersion) await refreshSession();
      return apiRequest(path, options, false);
    } catch (error) {
      enterAuthScreen();
      throw new Error("Oturum süren doldu. Tekrar giriş yap.");
    }
  }
  if (!response.ok) throw apiError(response, payload);
  return payload;
}

function refreshSession() {
  if (!refreshPromise) {
    refreshPromise = (async () => {
      await apiRequest("/auth/refresh", { method: "POST" }, false);
      authSessionVersion++;
    })().finally(() => {
      refreshPromise = null;
    });
  }
  return refreshPromise;
}

async function runAuthAction(button, label, action) {
  if (authActionInProgress || button.disabled) return;
  authActionInProgress = true;

  const buttons = [...authScreen.querySelectorAll("button")];
  const previousStates = buttons.map((item) => ({
    button: item,
    disabled: item.disabled,
    html: item.innerHTML
  }));
  buttons.forEach((item) => { item.disabled = true; });
  button.innerHTML = `<svg class="auth-spinner" aria-hidden="true" viewBox="0 0 24 24" fill="none"><path d="M12 3a9 9 0 1 0 9 9" stroke="currentColor" stroke-width="2.5" stroke-linecap="round"/></svg><span>${label}</span>`;
  button.setAttribute("aria-busy", "true");

  try {
    await action();
  } finally {
    previousStates.forEach(({ button: item, disabled, html }) => {
      item.disabled = disabled;
      item.innerHTML = html;
      item.removeAttribute("aria-busy");
    });
    authActionInProgress = false;
  }
}

function enterAuthScreen() {
  currentUser = null;
  previewMode = false;
  closeAccountMenu();
  appShell.hidden = true;
  authScreen.hidden = false;
  document.querySelector("#loginPassword").value = "";
  setAuthMode("login");
}

async function enterApp(user, isPreview = false) {
  currentUser = user;
  previewMode = isPreview;
  authScreen.hidden = true;
  appShell.hidden = false;
  const isAdmin = user?.role === "Admin";
  document.querySelector("#userNavigation").hidden = false;
  document.querySelector("#adminAreaButton").hidden = !isAdmin;
  closeAccountMenu();
  document.querySelector("#logoutButton").hidden = isPreview;
  document.querySelector(".preview-notice").hidden = !isPreview;
  document.querySelector("#profileName").textContent = isPreview
    ? "Örnek görünüm"
    : user?.displayName || user?.email || "Hesabım";
  document.querySelector("#profileRole").textContent = isAdmin ? "Yönetici" : isPreview ? "Kaydedilmez" : "Kişisel hesabım";
  document.querySelector("#accountEmail").textContent = isPreview
    ? "Örnek görünüm"
    : user?.email || "";
  const avatarInitial = (isPreview ? "Ö" : user?.displayName || user?.email || "H").trim().charAt(0).toLocaleUpperCase("tr");
  document.querySelector("#topbarAvatar").textContent = avatarInitial;

  navigateTo("overview");
  if (isPreview) {
    categories = [...defaultCategories];
    transactions = [];
    budgets = [];
    goals = [];
    accounts = [];
    pendingRecurring = [];
    fillCurrencyOptions([{ key: "TRY", name: "Türk lirası" }, { key: "USD", name: "ABD doları" }, { key: "EUR", name: "Euro" }]);
    fillGoldOptions(goldOptions);
    renderAll();
    return;
  }
  await loadBudgetData();
}

function closeAccountMenu() {
  document.querySelector("#accountMenuPanel").hidden = true;
  document.querySelector("#accountMenuToggle").setAttribute("aria-expanded", "false");
  document.querySelector("#accountMenuToggle").setAttribute("aria-label", "Hesap seçenekleri");
}

async function loadBudgetData() {
  try {
    const [remoteCategories, remoteTransactions, remoteBudgets, remoteGoals, remoteAccounts, remotePending] = await Promise.all([
      apiRequest("/categories"),
      apiRequest("/transactions"),
      apiRequest("/budgets"),
      apiRequest("/goals"),
      apiRequest("/accounts"),
      apiRequest("/recurring/pending")
    ]);
    categories = remoteCategories.filter((item) => !item.isArchived).map((item) => ({
      id: item.id, name: item.name, kind: item.kind, symbol: item.kind === "income" ? "↗" : "↘"
    }));
    const categoryNames = new Map(categories.map((category) => [category.id, category.name]));
    transactions = remoteTransactions.map((item) => ({
      id: item.id,
      ledgerType: item.type,
      accountId: item.accountId,
      categoryId: item.categoryId,
      title: item.title,
      amount: Number(item.amount),
      currency: item.currencyCode,
      date: item.occurredOn,
      note: item.note,
      type: item.type.startsWith("asset_") ? "asset" : item.type,
      assetType: item.assetType,
      assetQuantity: item.assetQuantity,
      category: categoryNames.get(item.categoryId) || "Arşivlenmiş kategori"
    }));
    budgets = remoteBudgets.map((item) => ({
      id: item.id,
      categoryId: item.categoryId,
      category: categoryNames.get(item.categoryId) || "Kategori",
      period: item.period,
      amount: Number(item.effectiveLimitAmount),
      baseAmount: Number(item.limitAmount),
      spentAmount: Number(item.spentAmount),
      currency: item.currencyCode,
      carryUnusedLimit: item.carryUnusedLimit
    }));
    goals = remoteGoals.map((item) => ({
      id: item.id, name: item.name, amount: Number(item.targetAmount), savedAmount: Number(item.savedAmount),
      currency: item.currencyCode, targetDate: item.targetDate
    }));
    accounts = remoteAccounts;
    pendingRecurring = remotePending;
    try {
      const catalog = await apiRequest("/market-data/catalog");
      fillCurrencyOptions(catalog.currencies);
      fillGoldOptions(catalog.goldTypes);
    } catch (error) {
      fillCurrencyOptions([{ key: "TRY", name: "Türk lirası" }]);
      showToast(`Fiyat listesi alınamadı: ${error.message}`);
    }
    renderAll();
  } catch (error) {
    showToast(error.message);
  }
}

function renderAll() {
  fillCategorySelect();
  fillAccountSelect();
  renderCategories();
  renderTransactions();
  renderBudgets();
  renderGoals();
  renderPendingRecurring();
  updateSummary();
}

function renderPendingRecurring() {
  const panel = document.querySelector("#pendingRecurring");
  panel.replaceChildren();
  panel.hidden = !pendingRecurring.length || previewMode;
  if (!pendingRecurring.length || previewMode) return;
  const heading = document.createElement("h2");
  heading.textContent = "Onay bekleyen düzenli kayıtlar";
  panel.append(heading);
  pendingRecurring.forEach((item) => {
    const row = document.createElement("div");
    row.className = "admin-user-row";
    const info = document.createElement("div");
    const title = document.createElement("strong");
    title.textContent = item.title;
    const detail = document.createElement("small");
    detail.textContent = `${item.scheduledOn} · ${formatAmount(item.amount, item.currencyCode)}`;
    info.append(title, detail);
    const actions = document.createElement("div");
    actions.className = "admin-row-actions";
    [["Onayla", "approve"], ["Atla", "reject"]].forEach(([label, action]) => {
      const button = document.createElement("button");
      button.className = "secondary-button";
      button.textContent = label;
      button.addEventListener("click", async () => {
        try {
          await apiRequest(`/recurring/pending/${item.id}/${action}`, { method: "POST", body: {} });
          await loadBudgetData();
        } catch (error) {
          showToast(error.message);
        }
      });
      actions.append(button);
    });
    row.append(info, actions);
    panel.append(row);
  });
}

function formatAmount(amount, currency = "TRY") {
  try {
    let formatter = amountFormatters.get(currency);
    if (!formatter) {
      formatter = new Intl.NumberFormat(currency === "TRY" ? "tr-TR" : "en-US", {
        style: "currency", currency, maximumFractionDigits: 2
      });
      amountFormatters.set(currency, formatter);
    }
    return formatter.format(Number(amount));
  } catch {
    return `${Number(amount).toLocaleString("tr-TR")} ${currency}`;
  }
}

function fillCurrencyOptions(options) {
  const selectedDisplay = document.querySelector("#displayCurrency").value || "TRY";
  const selectedEntry = document.querySelector("#entryCurrency").value || "TRY";
  const selectedBudget = document.querySelector("#budgetCurrency").value || "TRY";
  const selectedGoal = document.querySelector("#goalCurrency").value || "TRY";
  const selects = ["#displayCurrency", "#settingsCurrency", "#entryCurrency", "#budgetCurrency", "#goalCurrency"]
    .map((selector) => document.querySelector(selector));
  selects.forEach((select) => select.replaceChildren());
  options.forEach((item) => {
    for (const select of selects) {
      const option = document.createElement("option");
      option.value = item.key;
      option.textContent = `${item.key} · ${item.name}`;
      select.append(option);
    }
  });
  setIfAvailable("#displayCurrency", selectedDisplay);
  setIfAvailable("#settingsCurrency", document.querySelector("#displayCurrency").value);
  setIfAvailable("#entryCurrency", selectedEntry);
  setIfAvailable("#budgetCurrency", selectedBudget);
  setIfAvailable("#goalCurrency", selectedGoal);
}

function setIfAvailable(selector, value) {
  const select = document.querySelector(selector);
  for (const option of select.options) {
    if (option.value === value) {
      select.value = value;
      return;
    }
  }
}

function fillGoldOptions(options) {
  goldOptions = options;
  const select = document.querySelector("#entryGoldType");
  select.replaceChildren();
  options.forEach((item) => {
    const option = document.createElement("option");
    option.value = item.key;
    option.textContent = item.name;
    select.append(option);
  });
}

function fillCategorySelect() {
  const kind = activeEntryType === "income" ? "income" : "expense";
  const select = document.querySelector("#entryCategory");
  const budgetSelect = document.querySelector("#budgetCategory");
  select.replaceChildren();
  budgetSelect.replaceChildren();
  for (const category of categories) {
    if (category.kind === kind) {
      select.append(new Option(category.name, category.id));
    }
    if (category.kind === "expense") {
      budgetSelect.append(new Option(category.name, category.id));
    }
  }
}

function fillAccountSelect() {
  const select = document.querySelector("#entryAccount");
  select.replaceChildren(new Option("Hesap seçme", ""));
  accounts.forEach((account) => select.append(new Option(account.name, account.id)));
}

function renderCategories() {
  const grid = document.querySelector("#categoryGrid");
  grid.replaceChildren();
  categories.forEach((category) => {
    const card = document.createElement("article");
    card.className = "category-card";
    card.innerHTML = `<span class="category-symbol" aria-hidden="true">${category.symbol || "✳"}</span><div><strong></strong><small>${category.kind === "income" ? "Gelir kategorisi" : "Gider kategorisi"}</small></div><span class="category-actions"><button type="button" class="edit-category" aria-label="Kategoriyi düzenle">✎</button><button type="button" class="delete-category" aria-label="Kategoriyi sil">×</button></span>`;
    card.querySelector("strong").textContent = category.name;
    card.querySelector(".edit-category").addEventListener("click", () => {
      document.querySelector("#categoryId").value = category.id;
      document.querySelector("#categoryName").value = category.name;
      document.querySelector("#categoryKind").value = category.kind;
      document.querySelector("#categoryDialogTitle").textContent = "Kategoriyi düzenle";
      document.querySelector("#saveCategory").textContent = "Kaydet";
      categoryDialog.showModal();
    });
    card.querySelector(".delete-category").addEventListener("click", async () => {
      if (categories.length <= 1) {
        showToast("En az bir kategori kalmalı.");
        return;
      }
      if (previewMode) {
        categories = categories.filter((item) => item.id !== category.id);
      } else {
        try {
          await apiRequest(`/categories/${category.id}`, { method: "DELETE" });
          categories = categories.filter((item) => item.id !== category.id);
        } catch (error) {
          showToast(error.message);
          return;
        }
      }
      renderAll();
      showToast(`“${category.name}” kategorisi arşivlendi.`);
    });
    grid.append(card);
  });
}

function renderTransactions() {
  const recentRows = document.querySelector("#recentRows");
  const allRows = document.querySelector("#transactionRows");
  recentRows.replaceChildren();
  allRows.replaceChildren();
  const search = (document.querySelector("#transactionSearch")?.value || "").trim().toLocaleLowerCase("tr");
  const type = document.querySelector("#typeFilter")?.value || "all";
  const filtered = transactions.filter((item) => {
    const matchesText = `${item.title} ${item.category || ""}`.toLocaleLowerCase("tr").includes(search);
    return matchesText && (type === "all" || item.type === type);
  });
  filtered.slice(0, 5).forEach((item) => recentRows.append(makeTransactionRow(item, false)));
  filtered.forEach((item) => allRows.append(makeTransactionRow(item, true)));
  document.querySelector("#emptyTransactions").style.display = transactions.length ? "none" : "flex";
  document.querySelector("#allEmptyTransactions").style.display = filtered.length ? "none" : "flex";
}

function makeTransactionRow(item, showType) {
  const row = document.createElement("tr");
  const positive = item.type === "income";
  const negative = item.type === "expense";
  const typeLabel = positive ? "Gelir" : negative ? "Gider" : item.type === "transfer" ? "Aktarım" : item.type === "card_payment" ? "Kart ödemesi" : "Varlık";
  const prefix = positive ? "+" : negative ? "−" : "";
  const amountClass = positive ? "amount-positive" : negative ? "amount-negative" : "";
  row.innerHTML = `<td><span class="transaction-name"><i class="transaction-mark">${positive ? "↗" : item.type === "asset" ? "✦" : negative ? "↘" : "↔"}</i><span></span></span></td><td></td><td></td>${showType ? `<td><span class="trend ${positive ? "positive" : negative ? "negative" : "neutral"}">${typeLabel}</span></td>` : ""}<td class="align-right ${amountClass}"></td>`;
  row.querySelector(".transaction-name span").textContent = item.title;
  row.children[1].textContent = item.category || "—";
  row.children[2].textContent = new Date(`${item.date}T12:00:00`).toLocaleDateString("tr-TR", { day: "numeric", month: "short" });
  row.lastElementChild.textContent = `${prefix}${formatAmount(item.amount, item.currency)}`;
  return row;
}

function updateSummary() {
  const currency = document.querySelector("#displayCurrency").value || "TRY";
  const now = new Date();
  const currentMonthKey = now.getFullYear() * 12 + now.getMonth();
  const totals = { income: 0, expense: 0, balance: 0 };
  let spent = 0;
  for (const item of transactions) {
    if (item.currency !== currency) continue;
    const entryDate = new Date(`${item.date}T12:00:00`);
    const monthKey = entryDate.getFullYear() * 12 + entryDate.getMonth();
    if (monthKey === currentMonthKey) {
      if (item.type === "income") totals.income += item.amount;
      if (item.type === "expense") {
        totals.expense += item.amount;
        spent += item.amount;
      }
    }
    if (item.ledgerType === "income" || item.ledgerType === "asset_sale" || item.type === "income") {
      totals.balance += item.amount;
    }
    if (item.ledgerType === "expense" || item.ledgerType === "asset_purchase" || item.type === "expense") {
      totals.balance -= item.amount;
    }
  }
  document.querySelector("#incomeValue").textContent = formatAmount(totals.income, currency);
  document.querySelector("#expenseValue").textContent = formatAmount(totals.expense, currency);
  document.querySelector("#balanceValue").textContent = formatAmount(totals.balance, currency);

  const currencyBudgets = budgets.filter((budget) => budget.currency === currency);
  const budgetTotal = currencyBudgets.reduce((sum, budget) => sum + budget.amount, 0);
  document.querySelector("#budgetValue").textContent = formatAmount(Math.max(0, budgetTotal - spent), currency);
  renderMonthlyReport(totals.income, totals.expense, currency);
}

function renderBudgets() {
  const list = document.querySelector("#budgetList");
  list.replaceChildren();
  const currency = document.querySelector("#displayCurrency").value || "TRY";
  const currentBudgets = budgets.filter((budget) => budget.currency === currency);
  currentBudgets.forEach((budget) => {
    const start = budget.period === "weekly" ? startOfWeek(new Date()) : new Date(new Date().getFullYear(), new Date().getMonth(), 1);
    const end = budget.period === "weekly" ? new Date(start.getTime() + 7 * 86400000) : new Date(start.getFullYear(), start.getMonth() + 1, 1);
    const spent = budget.spentAmount ?? transactions.filter((item) => item.categoryId === budget.categoryId && item.currency === currency &&
      item.type === "expense" && new Date(`${item.date}T12:00:00`) >= start && new Date(`${item.date}T12:00:00`) < end)
      .reduce((sum, item) => sum + item.amount, 0);
    const card = document.createElement("article");
    card.className = "budget-item";
    card.innerHTML = `<div class="budget-item-top"><div><strong></strong><br><small></small></div><strong class="budget-amount"></strong></div><div class="progress-track"><span></span></div><small class="budget-progress-label"></small>`;
    card.querySelector(".budget-item-top strong").textContent = budget.category;
    card.querySelector(".budget-item-top small").textContent = budget.period === "weekly" ? "Haftalık sınır" : "Aylık sınır";
    card.querySelector(".budget-amount").textContent = formatAmount(budget.amount, currency);
    const percent = budget.amount ? Math.min(100, Math.round(spent / budget.amount * 100)) : 0;
    card.querySelector(".progress-track span").style.width = `${percent}%`;
    card.querySelector(".budget-progress-label").textContent = `${formatAmount(spent, currency)} harcandı`;
    list.append(card);
  });
  document.querySelector("#emptyBudgets").hidden = budgets.length > 0;
  const total = currentBudgets.reduce((sum, budget) => sum + budget.amount, 0);
  const spent = transactions.filter((item) => item.currency === currency && item.type === "expense" &&
    isInCurrentPeriod(item.date)).reduce((sum, item) => sum + item.amount, 0);
  document.querySelector("#budgetTotal").textContent = formatAmount(total, currency);
  document.querySelector("#budgetSpent").textContent = formatAmount(spent, currency);
  document.querySelector("#budgetRemaining").textContent = formatAmount(Math.max(0, total - spent), currency);
  document.querySelector("#dashboardSpent").textContent = formatAmount(spent, currency);
  document.querySelector("#dashboardAllocated").textContent = formatAmount(total, currency);
  document.querySelector("#dashboardBudgetProgress").style.width = `${total ? Math.min(100, Math.round(spent / total * 100)) : 0}%`;
  document.querySelector("#dashboardBudgetEmpty").hidden = budgets.length > 0;
  document.querySelector("#dashboardBudgetActive").hidden = budgets.length === 0;
  document.querySelector("#dashboardBudgetCount").textContent = `${budgets.length} kategori için bütçe belirledin`;
}

function renderGoals() {
  const list = document.querySelector("#goalList");
  list.replaceChildren();
  goals.forEach((goal) => {
    const card = document.createElement("article");
    card.className = "goal-item";
    card.innerHTML = `<div class="goal-item-top"><div><strong></strong><br><small></small></div><strong class="goal-amount"></strong></div><div class="progress-track"><span></span></div>`;
    card.querySelector(".goal-item-top strong").textContent = goal.name;
    card.querySelector(".goal-item-top small").textContent = `${formatAmount(goal.savedAmount || 0, goal.currency)} birikti`;
    card.querySelector(".goal-amount").textContent = formatAmount(goal.amount, goal.currency);
    card.querySelector(".progress-track span").style.width = `${goal.amount ? Math.min(100, goal.savedAmount / goal.amount * 100) : 0}%`;
    list.append(card);
  });
  document.querySelector("#emptyGoals").hidden = goals.length > 0;
}

function startOfWeek(date) {
  const result = new Date(date.getFullYear(), date.getMonth(), date.getDate());
  result.setDate(result.getDate() - ((result.getDay() + 6) % 7));
  return result;
}

function isInCurrentPeriod(dateValue) {
  const date = new Date(`${dateValue}T12:00:00`);
  const now = new Date();
  return date.getMonth() === now.getMonth() && date.getFullYear() === now.getFullYear();
}

function localDateString(date) {
  const year = date.getFullYear();
  const month = String(date.getMonth() + 1).padStart(2, "0");
  const day = String(date.getDate()).padStart(2, "0");
  return `${year}-${month}-${day}`;
}

function renderMonthlyReport(income, expense, currency) {
  document.querySelector("#reportIncome").textContent = formatAmount(income, currency);
  document.querySelector("#reportExpense").textContent = formatAmount(expense, currency);
  document.querySelector("#reportNet").textContent = formatAmount(income - expense, currency);
  document.querySelector("#reportEmpty").hidden = income === 0 && expense === 0;
}

async function loadMonthlyReport() {
  if (previewMode) {
    const now = new Date();
    const items = transactions.filter((item) => {
      const date = new Date(`${item.date}T12:00:00`);
      return date.getMonth() === now.getMonth() && date.getFullYear() === now.getFullYear();
    });
    const currency = document.querySelector("#displayCurrency").value || "TRY";
    const income = items.filter((item) => item.type === "income" && item.currency === currency).reduce((sum, item) => sum + item.amount, 0);
    const expense = items.filter((item) => item.type === "expense" && item.currency === currency).reduce((sum, item) => sum + item.amount, 0);
    renderMonthlyReport(income, expense, currency);
    return;
  }
  try {
    const now = new Date();
    const report = await apiRequest(`/reports/monthly?year=${now.getFullYear()}&month=${now.getMonth() + 1}`);
    const currency = document.querySelector("#displayCurrency").value || "TRY";
    const total = report.totals.find((item) => item.currencyCode === currency) || { income: 0, expense: 0 };
    renderMonthlyReport(total.income, total.expense, currency);
    const container = document.querySelector("#reportCategories");
    container.replaceChildren();
    const heading = document.createElement("h2");
    heading.textContent = "Kategori özeti";
    container.append(heading);
    const rows = report.categories.filter((item) => item.currencyCode === currency);
    if (!rows.length) {
      const empty = document.createElement("p");
      empty.className = "muted";
      empty.textContent = "Bu ay için kategori hareketi yok.";
      container.append(empty);
      return;
    }
    rows.forEach((item) => {
      const row = document.createElement("p");
      row.className = "report-category-row";
      row.textContent = `${item.category} · ${item.type === "income" ? "Gelir" : "Gider"} · ${formatAmount(item.amount, currency)}`;
      container.append(row);
    });
  } catch (error) {
    showToast(error.message);
  }
}

function openTransactionDialog() {
  document.querySelector("#transactionForm").reset();
  document.querySelector("#entryDate").value = localDateString(new Date());
  activeEntryType = "expense";
  document.querySelector("#entryType").value = "expense";
  document.querySelectorAll("[data-entry-type]").forEach((button) => button.classList.toggle("active", button.dataset.entryType === "expense"));
  document.querySelector("#assetFields").hidden = true;
  document.querySelector("#goldHint").hidden = true;
  fillCategorySelect();
  dialog.showModal();
}

function updateEntryType(type) {
  activeEntryType = type;
  document.querySelector("#entryType").value = type;
  document.querySelectorAll("[data-entry-type]").forEach((button) => button.classList.toggle("active", button.dataset.entryType === type));
  document.querySelector("#assetFields").hidden = type !== "asset";
  fillCategorySelect();
}

async function updateGoldQuote() {
  const hint = document.querySelector("#goldHint");
  if (previewMode || !currentUser || !goldOptions.length) return;
  hint.hidden = false;
  hint.textContent = "Güncel fiyat alınıyor…";
  try {
    const item = document.querySelector("#entryGoldType").value;
    const currency = document.querySelector("#entryCurrency").value || "TRY";
    const quote = await apiRequest(`/market-data/quote?type=gold&item=${encodeURIComponent(item)}&targetCurrency=${encodeURIComponent(currency)}`);
    hint.textContent = `Güncel tahmini değer: ${formatAmount(quote.amount, quote.currencyCode)}${quote.isStale ? " · Son bilinen fiyat" : ""}. Kaydedilen tutar senin ödediğin tutar olacak.`;
  } catch (error) {
    hint.textContent = `Güncel fiyat alınamadı: ${error.message}`;
  }
}

async function createTransaction(event) {
  event.preventDefault();
  const amount = Number(document.querySelector("#entryAmount").value);
  if (!Number.isFinite(amount) || amount <= 0) {
    showToast("Sıfırdan büyük bir tutar gir.");
    return;
  }
  const payload = {
    accountId: document.querySelector("#entryAccount").value || null,
    categoryId: document.querySelector("#entryCategory").value || null,
    type: activeEntryType === "asset" ? "asset_purchase" : activeEntryType,
    title: document.querySelector("#entryTitle").value.trim(),
    amount,
    currencyCode: document.querySelector("#entryCurrency").value,
    occurredOn: document.querySelector("#entryDate").value,
    note: document.querySelector("#entryNote").value.trim() || null,
    assetType: activeEntryType === "asset" ? document.querySelector("#entryGoldType").value : null,
    assetQuantity: activeEntryType === "asset" ? Number(document.querySelector("#entryAssetQuantity").value) : null,
    unitPriceAtTransaction: null
  };
  if (activeEntryType === "asset" && (!payload.assetQuantity || payload.assetQuantity <= 0)) {
    showToast("Altın miktarını sıfırdan büyük gir.");
    return;
  }
  try {
    if (previewMode) {
      transactions.unshift({
        ...payload, id: crypto.randomUUID(), category: categories.find((item) => item.id === payload.categoryId)?.name || "—",
        currency: payload.currencyCode, date: payload.occurredOn, type: activeEntryType,
        goldType: goldOptions.find((item) => item.key === payload.assetType)?.name
      });
      renderAll();
    } else {
      await apiRequest("/transactions", { method: "POST", body: payload });
      await loadBudgetData();
    }
    dialog.close();
    showToast(previewMode ? "Bu hareket yalnızca örnek görünümde eklendi." : "Hareket kaydedildi.");
  } catch (error) {
    showToast(error.message);
  }
}

function openBudgetDialog() {
  if (document.querySelector("#budgetCategory").options.length === 0) {
    showToast("Önce bir gider kategorisi ekle.");
    navigateTo("categories");
    return;
  }
  document.querySelector("#budgetForm").reset();
  document.querySelector("#budgetCurrency").value = document.querySelector("#displayCurrency").value || "TRY";
  document.querySelector("#budgetDialog").showModal();
}

function createBudgetStart(period) {
  const now = new Date();
  if (period === "monthly") return new Date(now.getFullYear(), now.getMonth(), 1);
  return startOfWeek(now);
}

async function createBudget(event) {
  event.preventDefault();
  const amount = Number(document.querySelector("#budgetAmount").value);
  if (!Number.isFinite(amount) || amount <= 0) {
    showToast("Sıfırdan büyük bir bütçe tutarı gir.");
    return;
  }
  const categoryId = document.querySelector("#budgetCategory").value;
  const period = document.querySelector("#budgetPeriod").value;
  const currency = document.querySelector("#budgetCurrency").value;
  if (budgets.some((budget) => budget.categoryId === categoryId && budget.period === period)) {
    showToast("Bu kategori ve dönem için zaten bir bütçe var.");
    return;
  }
  try {
    if (previewMode) {
      budgets.push({ id: crypto.randomUUID(), categoryId, category: categories.find((item) => item.id === categoryId)?.name, period, amount, currency });
      renderAll();
    } else {
      await apiRequest("/budgets", {
        method: "POST",
        body: {
          categoryId, period, limitAmount: amount, currencyCode: currency,
          carryUnusedLimit: document.querySelector("#carryBudget").checked,
          startsOn: localDateString(createBudgetStart(period))
        }
      });
      await loadBudgetData();
    }
    document.querySelector("#budgetDialog").close();
    showToast(previewMode ? "Bütçe örnek görünümde oluşturuldu." : "Bütçe oluşturuldu.");
  } catch (error) {
    showToast(error.message);
  }
}

function openGoalDialog() {
  document.querySelector("#goalForm").reset();
  document.querySelector("#goalCurrency").value = document.querySelector("#displayCurrency").value || "TRY";
  document.querySelector("#goalDialog").showModal();
}

async function createGoal(event) {
  event.preventDefault();
  const amount = Number(document.querySelector("#goalAmount").value);
  const name = document.querySelector("#goalName").value.trim();
  const currency = document.querySelector("#goalCurrency").value;
  if (!name || !Number.isFinite(amount) || amount <= 0) {
    showToast("Hedef adı ve sıfırdan büyük bir tutar gir.");
    return;
  }
  try {
    if (previewMode) {
      goals.push({ id: crypto.randomUUID(), name, amount, savedAmount: 0, currency });
      renderGoals();
    } else {
      await apiRequest("/goals", { method: "POST", body: { name, targetAmount: amount, currencyCode: currency, targetDate: null } });
      await loadBudgetData();
    }
    document.querySelector("#goalDialog").close();
    showToast(previewMode ? "Hedef örnek görünümde oluşturuldu." : "Hedef oluşturuldu.");
  } catch (error) {
    showToast(error.message);
  }
}

async function saveCategory(event) {
  event.preventDefault();
  const name = document.querySelector("#categoryName").value.trim();
  const kind = document.querySelector("#categoryKind").value;
  const id = document.querySelector("#categoryId").value;
  if (!name) return;
  const duplicate = categories.some((category) => category.id !== id && category.name.toLocaleLowerCase("tr") === name.toLocaleLowerCase("tr"));
  if (duplicate) {
    showToast("Bu kategori zaten var.");
    return;
  }
  try {
    if (previewMode) {
      if (id) {
        categories = categories.map((item) => item.id === id ? { ...item, name, kind } : item);
      } else {
        categories.push({ id: crypto.randomUUID(), name, kind, symbol: "✳" });
      }
      renderAll();
    } else if (id) {
      await apiRequest(`/categories/${id}`, { method: "PUT", body: { name, kind } });
      await loadBudgetData();
    } else {
      await apiRequest("/categories", { method: "POST", body: { name, kind } });
      await loadBudgetData();
    }
    categoryDialog.close();
    showToast(id ? "Kategori güncellendi." : `“${name}” kategorisi eklendi.`);
  } catch (error) {
    showToast(error.message);
  }
}

function showAdminMessage(title, message) {
  const result = document.querySelector("#adminResult");
  result.replaceChildren();
  const heading = document.createElement("h2");
  heading.textContent = title;
  const paragraph = document.createElement("p");
  paragraph.className = "muted";
  paragraph.textContent = message;
  result.append(heading, paragraph);
  result.hidden = false;
  result.scrollIntoView({ behavior: "smooth", block: "nearest" });
  return result;
}

async function loadAdminSummary() {
  try {
    const summary = await apiRequest("/admin/summary");
    const result = showAdminMessage("Yönetim özeti", "");
    result.querySelector("p").remove();
    const strip = document.createElement("div");
    strip.className = "admin-summary";
    [["Kullanıcılar", summary.userCount], ["Etkin hesaplar", summary.activeUserCount], ["Yöneticiler", summary.adminCount]]
      .forEach(([label, value]) => {
        const card = document.createElement("div");
        card.className = "admin-summary-item";
        const name = document.createElement("span");
        name.textContent = label;
        const count = document.createElement("strong");
        count.textContent = String(value);
        card.append(name, count);
        strip.append(card);
      });
    result.append(strip);
  } catch (error) {
    showToast(error.message);
  }
}

async function showAdminUsers() {
  const result = showAdminMessage("Kullanıcılar", "E-posta, kayıt tarihi ve hesap durumu gösterilir; kişisel hareketler gizlidir.");
  try {
    const users = await apiRequest("/admin/users");
    const table = document.createElement("div");
    table.className = "admin-table";
    users.forEach((user) => {
      const row = document.createElement("div");
      row.className = "admin-user-row";
      const info = document.createElement("div");
      const email = document.createElement("strong");
      email.textContent = user.email;
      const status = document.createElement("small");
      status.textContent = `${user.isActive ? "Etkin" : "Kapalı"} · ${new Date(user.createdAt).toLocaleDateString("tr-TR")}`;
      info.append(email, status);
      const actions = document.createElement("div");
      actions.className = "admin-row-actions";
      const active = document.createElement("button");
      active.className = "secondary-button";
      active.textContent = user.isActive ? "Hesabı kapat" : "Hesabı aç";
      active.addEventListener("click", async () => {
        try {
          await apiRequest(`/admin/users/${user.id}/active`, { method: "PATCH", body: { isActive: !user.isActive } });
          await showAdminUsers();
        } catch (error) { showToast(error.message); }
      });
      const reset = document.createElement("button");
      reset.className = "secondary-button";
      reset.textContent = "Şifre yenile";
      reset.addEventListener("click", async () => {
        try {
          await apiRequest(`/admin/users/${user.id}/password-reset`, { method: "POST", body: {} });
          showToast("Şifre yenileme e-postası gönderildi.");
        } catch (error) { showToast(error.message); }
      });
      const remove = document.createElement("button");
      remove.className = "secondary-button danger-button";
      remove.textContent = "Sil";
      remove.addEventListener("click", async () => {
        const confirmationEmail = window.prompt(`${user.email} hesabını ve verilerini silmek için e-posta adresini yaz:`);
        if (confirmationEmail === null) return;
        try {
          await apiRequest(`/admin/users/${user.id}`, { method: "DELETE", body: { confirmationEmail } });
          await showAdminUsers();
        } catch (error) { showToast(error.message); }
      });
      actions.append(active, reset, remove);
      row.append(info, actions);
      table.append(row);
    });
    if (!users.length) {
      const empty = document.createElement("p");
      empty.className = "muted";
      empty.textContent = "Kullanıcı bulunamadı.";
      table.append(empty);
    }
    result.append(table);
  } catch (error) {
    showToast(error.message);
  }
}

async function showAdminAdmins() {
  const result = showAdminMessage("Yöneticiler", "Yeni yöneticiye şifre belirleme bağlantısı e-postayla gönderilir.");
  const form = document.createElement("form");
  form.className = "admin-add-form";
  form.innerHTML = `<label class="field-label">E-posta<input type="email" required maxlength="320"></label><button class="primary-button" type="submit">Yönetici ekle</button>`;
  form.addEventListener("submit", async (event) => {
    event.preventDefault();
    try {
      await apiRequest("/admin/admins", { method: "POST", body: { email: form.querySelector("input").value } });
      showToast("Yönetici daveti gönderildi.");
      await showAdminAdmins();
    } catch (error) { showToast(error.message); }
  });
  result.append(form);
  try {
    const admins = await apiRequest("/admin/admins");
    admins.forEach((admin) => {
      const row = document.createElement("div");
      row.className = "admin-user-row";
      const info = document.createElement("div");
      const email = document.createElement("strong");
      email.textContent = admin.email;
      const status = document.createElement("small");
      status.textContent = admin.isActive ? "Etkin yönetici" : "Kapalı yönetici";
      info.append(email, status);
      const toggle = document.createElement("button");
      toggle.className = "secondary-button";
      toggle.textContent = admin.isActive ? "Kapat" : "Aç";
      toggle.addEventListener("click", async () => {
        try {
          await apiRequest(`/admin/admins/${admin.id}/active`, { method: "PATCH", body: { isActive: !admin.isActive } });
          await showAdminAdmins();
        } catch (error) { showToast(error.message); }
      });
      row.append(info, toggle);
      result.append(row);
    });
  } catch (error) { showToast(error.message); }
}

async function showAdminCategories() {
  const result = showAdminMessage("Kategori şablonları", "Yeni kullanıcı kayıtları ve boş yönetici çalışma alanlarının ilk kurulumu için kullanılır; mevcut kişisel kategorileri değiştirmez.");
  const form = document.createElement("form");
  form.className = "admin-add-form";
  form.innerHTML = `<label class="field-label">Kategori adı<input required maxlength="80"></label><label class="field-label">Tür<select><option value="expense">Gider</option><option value="income">Gelir</option></select></label><button class="primary-button" type="submit">Şablon ekle</button>`;
  form.addEventListener("submit", async (event) => {
    event.preventDefault();
    const fields = form.querySelectorAll("input,select");
    try {
      await apiRequest("/admin/category-templates", {
        method: "POST",
        body: { name: fields[0].value, kind: fields[1].value, isActive: true, sortOrder: 100 }
      });
      await showAdminCategories();
    } catch (error) { showToast(error.message); }
  });
  result.append(form);
  try {
    const templates = await apiRequest("/admin/category-templates");
    templates.forEach((item) => {
      const row = document.createElement("div");
      row.className = "admin-user-row";
      const info = document.createElement("div");
      const name = document.createElement("strong");
      name.textContent = item.name;
      const kind = document.createElement("small");
      kind.textContent = `${item.kind === "income" ? "Gelir" : "Gider"} · ${item.isActive ? "Yeni hesaplarda açık" : "Kapalı"}`;
      info.append(name, kind);
      const toggle = document.createElement("button");
      toggle.className = "secondary-button";
      toggle.textContent = item.isActive ? "Kapat" : "Aç";
      toggle.addEventListener("click", async () => {
        try {
          await apiRequest(`/admin/category-templates/${item.id}`, {
            method: "PUT",
            body: { name: item.name, kind: item.kind, isActive: !item.isActive, sortOrder: item.sortOrder }
          });
          await showAdminCategories();
        } catch (error) { showToast(error.message); }
      });
      row.append(info, toggle);
      result.append(row);
    });
  } catch (error) { showToast(error.message); }
}

async function runAdminAction(action) {
  try {
    if (action === "users") return await showAdminUsers();
    if (action === "admins") return await showAdminAdmins();
    if (action === "categories") return await showAdminCategories();
    if (action === "integration") {
      const result = await apiRequest("/admin/market-data/status");
      showAdminMessage("Fiyat bağlantısı", `Durum: ${result.status}. Gizli bağlantı bilgileri sunucuda kalır.`);
      return;
    }
    if (action === "reports") {
      const summary = await apiRequest("/admin/reports");
      showAdminMessage("Genel rapor", `Kullanıcı sayısı: ${summary.userCount} · Etkin hesap: ${summary.activeUserCount} · Yönetici: ${summary.adminCount}`);
      return;
    }
    if (action === "audit") {
      const entries = await apiRequest("/admin/audit");
      const result = showAdminMessage("Yönetici işlemleri", "");
      result.querySelector("p").remove();
      entries.forEach((entry) => {
        const row = document.createElement("p");
        row.className = "report-category-row";
        row.textContent = `${new Date(entry.createdAt).toLocaleString("tr-TR")} · ${entry.action} · ${entry.target}`;
        result.append(row);
      });
      return;
    }
  } catch (error) {
    showToast(error.message);
  }
}

document.querySelectorAll("[data-view-link]").forEach((link) => {
  link.addEventListener("click", (event) => {
    event.preventDefault();
    navigateTo(link.dataset.viewLink);
  });
});
document.querySelectorAll("[data-open-transaction], #openTransaction, #emptyAddTransaction")
  .forEach((button) => button.addEventListener("click", openTransactionDialog));
document.querySelectorAll("[data-close-dialog]")
  .forEach((button) => button.addEventListener("click", () => button.closest("dialog").close()));
document.querySelector("#menuToggle").addEventListener("click", (event) => {
  const sidebar = document.querySelector("#sidebar");
  sidebar.classList.toggle("open");
  const isOpen = sidebar.classList.contains("open");
  document.querySelector("#sidebarBackdrop").hidden = !isOpen;
  event.currentTarget.setAttribute("aria-expanded", String(isOpen));
  event.currentTarget.setAttribute("aria-label", isOpen ? "Menüyü kapat" : "Menüyü aç");
});
document.querySelector("#accountMenuToggle").addEventListener("click", (event) => {
  const panel = document.querySelector("#accountMenuPanel");
  const isOpen = panel.hidden;
  panel.hidden = !isOpen;
  event.currentTarget.setAttribute("aria-expanded", String(isOpen));
  event.currentTarget.setAttribute("aria-label", isOpen ? "Hesap menüsünü kapat" : "Hesap seçenekleri");
});
document.querySelector("#adminAreaButton").addEventListener("click", () => {
  const isOnAdminView = document.querySelector("#view-admin").classList.contains("active");
  closeAccountMenu();
  navigateTo(isOnAdminView ? "overview" : "admin");
});
document.querySelector("#sidebarBackdrop").addEventListener("click", () => {
  document.querySelector("#sidebar").classList.remove("open");
  document.querySelector("#sidebarBackdrop").hidden = true;
  document.querySelector("#menuToggle").setAttribute("aria-expanded", "false");
  document.querySelector("#menuToggle").setAttribute("aria-label", "Menüyü aç");
});
document.addEventListener("click", (event) => {
  if (!document.querySelector("#accountMenu").contains(event.target)) closeAccountMenu();
});
document.addEventListener("keydown", (event) => {
  if (event.key === "Escape") {
    closeAccountMenu();
    document.querySelector("#sidebar").classList.remove("open");
    document.querySelector("#sidebarBackdrop").hidden = true;
    document.querySelector("#menuToggle").setAttribute("aria-expanded", "false");
    document.querySelector("#menuToggle").setAttribute("aria-label", "Menüyü aç");
  }
});
document.querySelector(".notice-close").addEventListener("click", () => document.querySelector(".preview-notice").hidden = true);
document.querySelectorAll("[data-entry-type]").forEach((button) => {
  button.addEventListener("click", () => updateEntryType(button.dataset.entryType));
});
document.querySelector("#transactionForm").addEventListener("submit", createTransaction);
document.querySelector("#entryCurrency").addEventListener("change", updateGoldQuote);
document.querySelector("#entryGoldType").addEventListener("change", updateGoldQuote);
document.querySelector("#entryAccount").addEventListener("change", (event) => {
  const account = accounts.find((item) => item.id === event.target.value);
  if (account) setIfAvailable("#entryCurrency", account.currencyCode);
});
document.querySelector("#transactionSearch").addEventListener("input", renderTransactions);
document.querySelector("#typeFilter").addEventListener("change", renderTransactions);
document.querySelector("#displayCurrency").addEventListener("change", () => {
  document.querySelector("#settingsCurrency").value = document.querySelector("#displayCurrency").value;
  renderBudgets();
  updateSummary();
});
document.querySelector("#settingsCurrency").addEventListener("change", (event) => {
  document.querySelector("#displayCurrency").value = event.target.value;
  renderBudgets();
  updateSummary();
});
document.querySelector("#addCategory").addEventListener("click", () => {
  document.querySelector("#categoryForm").reset();
  document.querySelector("#categoryId").value = "";
  document.querySelector("#categoryDialogTitle").textContent = "Kategori ekle";
  document.querySelector("#saveCategory").textContent = "Ekle";
  categoryDialog.showModal();
});
document.querySelector("#categoryForm").addEventListener("submit", saveCategory);
document.querySelectorAll("#addBudget, #emptyAddBudget").forEach((button) => button.addEventListener("click", openBudgetDialog));
document.querySelector("#budgetForm").addEventListener("submit", createBudget);
document.querySelectorAll("#addGoal, #emptyAddGoal").forEach((button) => button.addEventListener("click", openGoalDialog));
document.querySelector("#goalForm").addEventListener("submit", createGoal);
document.querySelectorAll(".theme-choice").forEach((button) => {
  button.addEventListener("click", () => {
    document.documentElement.dataset.theme = button.dataset.theme;
    document.querySelectorAll(".theme-choice").forEach((option) => option.classList.toggle("selected", option === button));
    try {
      localStorage.setItem("dailybudget-theme", button.dataset.theme);
    } catch {
      showToast("Tema bu ekranda değişti ancak tarayıcıya kaydedilemedi.");
      return;
    }
    showToast(`${button.textContent.trim()} görünüş seçildi.`);
  });
});
document.querySelectorAll("[data-admin-action]").forEach((button) => {
  button.addEventListener("click", () => {
    runAdminAction(button.dataset.adminAction);
  });
});

document.querySelectorAll("[data-auth-mode]").forEach((button) => {
  button.addEventListener("click", () => setAuthMode(button.dataset.authMode));
});
document.querySelector("#loginForm").addEventListener("submit", async (event) => {
  event.preventDefault();
  await runAuthAction(event.currentTarget.querySelector('[type="submit"]'), "Giriş yapılıyor...", async () => {
    try {
      await apiRequest("/auth/login", {
        method: "POST",
        body: { email: document.querySelector("#loginEmail").value, password: document.querySelector("#loginPassword").value }
      }, false);
      authSessionVersion++;
      const user = await apiRequest("/auth/me", {}, false);
      await enterApp(user);
    } catch (error) { showAuthMessage(error.message, true); }
  });
});
document.querySelector("#registerForm").addEventListener("submit", async (event) => {
  event.preventDefault();
  await runAuthAction(event.currentTarget.querySelector('[type="submit"]'), "Kayıt oluşturuluyor...", async () => {
    try {
      const email = document.querySelector("#registerEmail").value;
      await apiRequest("/auth/register", {
        method: "POST",
        body: { email, password: document.querySelector("#registerPassword").value, displayName: document.querySelector("#registerName").value || null }
      }, false);
      document.querySelector("#verifyEmail").value = email;
      setAuthMode("verify");
      showAuthMessage("Doğrulama kodunu e-postana gönderdik.");
    } catch (error) { showAuthMessage(error.message, true); }
  });
});
document.querySelector("#verifyForm").addEventListener("submit", async (event) => {
  event.preventDefault();
  await runAuthAction(event.currentTarget.querySelector('[type="submit"]'), "Doğrulanıyor...", async () => {
    try {
      await apiRequest("/auth/verify-email", {
        method: "POST",
        body: { email: document.querySelector("#verifyEmail").value, code: document.querySelector("#verifyCode").value }
      }, false);
      setAuthMode("login");
      document.querySelector("#loginEmail").value = document.querySelector("#verifyEmail").value;
      showAuthMessage("E-posta adresin doğrulandı. Giriş yapabilirsin.");
    } catch (error) { showAuthMessage(error.message, true); }
  });
});
document.querySelector("#resendVerification").addEventListener("click", async () => {
  await runAuthAction(document.querySelector("#resendVerification"), "Gönderiliyor...", async () => {
    try {
      await apiRequest("/auth/resend-verification", { method: "POST", body: { email: document.querySelector("#verifyEmail").value } }, false);
      showAuthMessage("E-posta kayıtlıysa yeni kod gönderdik.");
    } catch (error) { showAuthMessage(error.message, true); }
  });
});
document.querySelector("#forgotForm").addEventListener("submit", async (event) => {
  event.preventDefault();
  await runAuthAction(event.currentTarget.querySelector('[type="submit"]'), "Gönderiliyor...", async () => {
    try {
      await apiRequest("/auth/forgot-password", { method: "POST", body: { email: document.querySelector("#forgotEmail").value } }, false);
      showAuthMessage("E-posta kayıtlıysa şifre yenileme bağlantısı gönderdik.");
    } catch (error) { showAuthMessage(error.message, true); }
  });
});
document.querySelector("#resetForm").addEventListener("submit", async (event) => {
  event.preventDefault();
  await runAuthAction(event.currentTarget.querySelector('[type="submit"]'), "Güncelleniyor...", async () => {
    try {
      await apiRequest("/auth/reset-password", {
        method: "POST",
        body: {
          email: document.querySelector("#resetEmail").value,
          code: document.querySelector("#resetCode").value,
          password: document.querySelector("#resetPassword").value
        }
      }, false);
      setAuthMode("login");
      document.querySelector("#loginEmail").value = document.querySelector("#resetEmail").value;
      showAuthMessage("Şifren güncellendi. Giriş yapabilirsin.");
    } catch (error) { showAuthMessage(error.message, true); }
  });
});
document.querySelector("#guestPreview").addEventListener("click", () => enterApp(null, true));
async function logout() {
  try {
    await apiRequest("/auth/logout", { method: "POST" }, false);
  } catch (error) {
    showToast(error.message);
  }
  enterAuthScreen();
}
document.querySelector("#logoutButton").addEventListener("click", logout);
document.querySelector("#exportCsv").addEventListener("click", () => {
  if (previewMode) return showToast("Örnek görünümden dosya indirilemez.");
  window.location.href = "/api/reports/export?format=csv";
});
document.querySelector("#exportJson").addEventListener("click", () => {
  if (previewMode) return showToast("Örnek görünümden dosya indirilemez.");
  window.location.href = "/api/reports/export?format=json";
});

document.querySelector("#todayLabel").textContent = new Date()
  .toLocaleDateString("tr-TR", { weekday: "long", day: "numeric", month: "long" }).toLocaleUpperCase("tr");

try {
  const savedTheme = localStorage.getItem("dailybudget-theme");
  if (["blue", "green", "violet", "rose"].includes(savedTheme)) {
    document.documentElement.dataset.theme = savedTheme;
    document.querySelectorAll(".theme-choice").forEach((button) => button.classList.toggle("selected", button.dataset.theme === savedTheme));
  }
} catch {
  showToast("Kayıtlı görünüş tercihi okunamadı.");
}

async function restoreSession() {
  if (query.has("verifyEmail") || query.has("resetPassword")) return;
  try {
    await fetchCsrfToken();
    let user;
    try {
      user = await apiRequest("/auth/me", {}, false);
    } catch (error) {
      if (error.status !== 401) throw error;
      await refreshSession();
      user = await apiRequest("/auth/me", {}, false);
    }
    await enterApp(user);
  } catch (error) {
    if (error.status && error.status !== 401) console.error(error);
    setAuthMode("login");
  }
}

const query = new URLSearchParams(window.location.search);
if (query.has("verifyEmail")) {
  document.querySelector("#verifyEmail").value = query.get("verifyEmail");
  document.querySelector("#verifyCode").value = query.get("code") || "";
  setAuthMode("verify");
  history.replaceState(null, "", window.location.pathname);
} else if (query.has("resetPassword")) {
  document.querySelector("#resetEmail").value = query.get("resetPassword");
  document.querySelector("#resetCode").value = query.get("code") || "";
  setAuthMode("reset");
  history.replaceState(null, "", window.location.pathname);
}

restoreSession();
