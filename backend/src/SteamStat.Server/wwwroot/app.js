// Steam Stat Server 管理页：原生 JS，不依赖任何框架。所有来自服务端的文字一律经 textContent 写入。
'use strict'

const API = '/api/v1'
const TOKEN_KEY = 'steam-stat-server.admin'

const MESSAGES = {
  en: {
    signOut: 'Sign out',
    adminTitle: 'Admin token',
    adminDesc: 'Paste the token from the admin-token file in the server data folder. It is kept in this tab only.',
    adminToken: 'ssa_…',
    signIn: 'Sign in',
    badToken: 'The server did not accept this token.',
    accounts: 'Steam accounts',
    accountsDesc: 'Accounts signed in here are recorded around the clock. They sign in again after a restart and are invisible by default.',
    addAccount: 'Sign in to Steam',
    noAccounts: 'No Steam account yet.',
    loginTitle: 'Sign in to Steam',
    cancel: 'Cancel',
    methodQr: 'QR code (Steam mobile app)',
    methodCredentials: 'Account and password',
    username: 'Account name',
    password: 'Password',
    persona: 'Status after sign-in',
    personaInvisible: 'Invisible',
    personaOnline: 'Online',
    personaAway: 'Away',
    personaOffline: 'Offline',
    startLogin: 'Start',
    guardCode: 'Steam Guard code',
    submit: 'Submit',
    confirmInApp: 'I confirmed it in the Steam app',
    useCode: 'Enter a code instead',
    loginState: {
      connecting: 'Connecting to Steam…',
      authenticating: 'Signing in…',
      qrCode: 'Scan the QR code with the Steam mobile app.',
      guardCodeNeeded: 'Enter the Steam Guard code.',
      deviceConfirmationNeeded: 'Confirm the sign-in in the Steam mobile app.',
      success: 'Signed in.',
      error: 'Sign-in failed: {0}',
      cancelled: 'Sign-in cancelled.',
    },
    sync: 'Sync',
    syncJoined: 'Joined the sync vault {0}. Last sync: {1}.',
    syncNotJoined: 'Not part of a sync yet. Set up sync with "Self-hosted server" storage on a desktop first, then enter the same passphrase here (or from the desktop settings).',
    syncNoVault: 'No sync vault exists on this server yet. Set up sync with "Self-hosted server" storage on a desktop first.',
    passphrase: 'Sync passphrase',
    join: 'Join',
    joined: 'Joined the sync.',
    devices: 'Paired devices',
    devicesDesc: 'Pairing codes are valid for 10 minutes and work once. Enter one in Settings → Self-hosted server on a desktop.',
    createCode: 'Create pairing code',
    remove: 'Remove',
    removeConfirm: 'Remove {0}?',
    online: 'online',
    never: 'never',
    autoLogin: 'Auto sign-in',
    logs: 'Log',
    refresh: 'Refresh',
    failed: 'Request failed ({0}).',
    state: { online: 'Online', connecting: 'Connecting', offline: 'Offline', reauth: 'Sign in again' },
  },
  zh: {
    signOut: '退出',
    adminTitle: '管理令牌',
    adminDesc: '粘贴服务端数据目录里 admin-token 文件的内容。只保存在这个标签页里。',
    adminToken: 'ssa_…',
    signIn: '进入',
    badToken: '服务端不认这个令牌。',
    accounts: 'Steam 账号',
    accountsDesc: '在这里登录的账号会被 7×24 小时记录，服务端重启后自动登录，默认隐身。',
    addAccount: '登录 Steam',
    noAccounts: '还没有 Steam 账号。',
    loginTitle: '登录 Steam',
    cancel: '取消',
    methodQr: '扫码（Steam 手机应用）',
    methodCredentials: '账号密码',
    username: '账号名',
    password: '密码',
    persona: '登录后的状态',
    personaInvisible: '隐身',
    personaOnline: '在线',
    personaAway: '离开',
    personaOffline: '离线',
    startLogin: '开始',
    guardCode: 'Steam 令牌验证码',
    submit: '提交',
    confirmInApp: '已在 Steam 应用里确认',
    useCode: '改用验证码',
    loginState: {
      connecting: '正在连接 Steam…',
      authenticating: '正在登录…',
      qrCode: '用 Steam 手机应用扫描二维码。',
      guardCodeNeeded: '请输入 Steam 令牌验证码。',
      deviceConfirmationNeeded: '请在 Steam 手机应用里确认登录。',
      success: '已登录。',
      error: '登录失败：{0}',
      cancelled: '已取消登录。',
    },
    sync: '同步',
    syncJoined: '已加入同步保险库 {0}，上次同步：{1}。',
    syncNotJoined: '还没加入同步。先在桌面端用「自建服务端」存储设置好同步，再在这里（或桌面端设置里）输入同一个口令。',
    syncNoVault: '服务端上还没有同步保险库。先在桌面端用「自建服务端」存储设置同步。',
    passphrase: '同步口令',
    join: '加入',
    joined: '已加入同步。',
    devices: '已配对的设备',
    devicesDesc: '配对码 10 分钟内有效、只能用一次。在桌面端「设置 → 自建服务端」里输入。',
    createCode: '生成配对码',
    remove: '移除',
    removeConfirm: '移除 {0}？',
    online: '在线',
    never: '从未',
    autoLogin: '自动登录',
    logs: '日志',
    refresh: '刷新',
    failed: '请求失败（{0}）。',
    state: { online: '在线', connecting: '连接中', offline: '离线', reauth: '需要重新登录' },
  },
}

const messages = navigator.language.toLowerCase().startsWith('zh') ? MESSAGES.zh : MESSAGES.en
const $ = id => document.getElementById(id)

function format(text, ...values) {
  return text.replace(/\{(\d)\}/g, (_, index) => String(values[Number(index)] ?? ''))
}

function applyMessages() {
  document.documentElement.lang = messages === MESSAGES.zh ? 'zh-CN' : 'en'
  for (const element of document.querySelectorAll('[data-i18n]')) {
    element.textContent = messages[element.dataset.i18n] ?? element.dataset.i18n
  }
  for (const element of document.querySelectorAll('[data-i18n-placeholder]')) {
    element.placeholder = messages[element.dataset.i18nPlaceholder] ?? ''
  }
}

let toastTimer = 0
function toast(text) {
  const element = $('toast')
  element.textContent = text
  element.hidden = false
  clearTimeout(toastTimer)
  toastTimer = setTimeout(() => {
    element.hidden = true
  }, 4000)
}

function time(seconds) {
  return seconds ? new Date(seconds * 1000).toLocaleString() : messages.never
}

class ApiError extends Error {
  constructor(status, code) {
    super(code || String(status))
    this.status = status
  }
}

async function api(method, path, body) {
  const headers = { Authorization: `Bearer ${sessionStorage.getItem(TOKEN_KEY) ?? ''}` }
  if (body !== undefined) {
    headers['Content-Type'] = 'application/json'
  }
  const response = await fetch(API + path, { method, headers, body: body === undefined ? undefined : JSON.stringify(body), cache: 'no-store' })
  if (response.status === 401) {
    signOut()
    throw new ApiError(401, 'unauthorized')
  }
  const text = await response.text()
  const json = text ? JSON.parse(text) : null
  if (!response.ok) {
    throw new ApiError(response.status, json?.error)
  }
  return json
}

function el(tag, options = {}, ...children) {
  const element = document.createElement(tag)
  if (options.className) {
    element.className = options.className
  }
  if (options.text !== undefined) {
    element.textContent = options.text
  }
  for (const child of children) {
    element.append(child)
  }
  return element
}

// ---------------------------------------------------------------- 状态

let refreshTimer = 0
let loginTimer = 0

async function refresh() {
  try {
    const [status, health] = await Promise.all([api('GET', '/status'), api('GET', '/health')])
    $('version').textContent = `v${health.version}`
    renderAccounts(status.accounts)
    renderSync(status.sync)
    renderDevices(status.devices)
    if (status.loginInProgress && $('login').hidden) {
      openLogin()
    }
  }
  catch (error) {
    if (error.status !== 401) {
      toast(format(messages.failed, error.message))
    }
  }
}

function renderAccounts(accounts) {
  const list = $('accounts')
  list.replaceChildren()
  $('accounts-empty').hidden = accounts.length > 0
  for (const account of accounts) {
    const avatar = el('img', { className: 'avatar' })
    avatar.alt = ''
    avatar.src = `https://avatars.akamai.steamstatic.com/${/^[0-9a-f]{40}$/.test(account.avatarHash ?? '') ? account.avatarHash : 'fef49e7fa7e1997310d705b2a6158ff8dc1cdfeb'}.jpg`
    const name = el('div', { className: 'grow' },
      el('div', { text: account.personaName ? `${account.personaName} (${account.accountName})` : account.accountName }),
      el('div', { className: 'muted' }, el('span', { className: `dot ${account.state}` }), ` ${messages.state[account.state] ?? account.state}`),
    )
    const autoLogin = el('input')
    autoLogin.type = 'checkbox'
    autoLogin.checked = account.autoLogin
    autoLogin.disabled = !account.remembered
    autoLogin.addEventListener('change', () => void act(() => api('PUT', `/steam/accounts/${encodeURIComponent(account.accountName)}`, { autoLogin: autoLogin.checked })))
    const remove = el('button', { className: 'danger', text: messages.remove })
    remove.type = 'button'
    remove.addEventListener('click', () => {
      if (confirm(format(messages.removeConfirm, account.accountName))) {
        void act(() => api('DELETE', `/steam/accounts/${encodeURIComponent(account.accountName)}`))
      }
    })
    list.append(el('li', {}, avatar, name, el('label', {}, autoLogin, ` ${messages.autoLogin}`), remove))
  }
}

function renderSync(sync) {
  if (sync.joined) {
    $('sync-state').textContent = format(messages.syncJoined, sync.vaultId ?? '', time(sync.lastSyncAt))
  }
  else {
    $('sync-state').textContent = sync.vaultExists ? messages.syncNotJoined : messages.syncNoVault
  }
  $('sync-form').hidden = sync.joined || !sync.vaultExists
}

function renderDevices(devices) {
  const list = $('devices')
  list.replaceChildren()
  for (const device of devices) {
    const remove = el('button', { className: 'danger', text: messages.remove })
    remove.type = 'button'
    remove.addEventListener('click', () => {
      if (confirm(format(messages.removeConfirm, device.name))) {
        void act(() => api('DELETE', `/devices/${encodeURIComponent(device.deviceId)}`))
      }
    })
    list.append(el('li', {},
      el('span', { className: `dot ${device.online ? 'online' : ''}` }),
      el('div', { className: 'grow' },
        el('div', { text: device.name }),
        el('div', { className: 'muted', text: [device.platform, device.appVersion && `v${device.appVersion}`, device.online ? messages.online : time(device.lastSeenAt)].filter(Boolean).join(' · ') }),
      ),
      remove,
    ))
  }
}

async function act(action) {
  try {
    await action()
  }
  catch (error) {
    if (error.status !== 401) {
      toast(format(messages.failed, error.message))
    }
  }
  await refresh()
}

async function loadLogs() {
  try {
    const lines = await api('GET', '/logs?limit=300')
    $('logs').textContent = lines.slice().reverse().map(line => `${time(line.at)}  ${line.level.padEnd(5)}  ${line.message}`).join('\n')
  }
  catch (error) {
    if (error.status !== 401) {
      toast(format(messages.failed, error.message))
    }
  }
}

// ---------------------------------------------------------------- Steam 登录（轮询，WebSocket 在浏览器里带不了令牌头）

function loginMethod() {
  return document.querySelector('input[name="login-method"]:checked').value
}

function openLogin() {
  $('login').hidden = false
  $('login-open').disabled = true
  pollLogin()
}

function closeLogin() {
  $('login').hidden = true
  $('login-open').disabled = false
  clearTimeout(loginTimer)
  $('login-qr').hidden = true
  $('guard-form').hidden = true
  $('device-confirm').hidden = true
  $('login-status').textContent = ''
}

async function pollLogin() {
  clearTimeout(loginTimer)
  try {
    const state = await api('GET', '/steam/login')
    showLoginEvent(state.last)
    $('login-start').disabled = state.inProgress
    if (state.inProgress) {
      loginTimer = setTimeout(pollLogin, 1500)
    }
    else if (state.last?.type === 'success') {
      void refresh()
    }
  }
  catch {
    loginTimer = setTimeout(pollLogin, 5000)
  }
}

function showLoginEvent(event) {
  const type = event?.type
  const data = event?.data ?? {}
  const text = messages.loginState[type]
  $('login-status').textContent = text ? format(text, data.message ?? data.errorCode ?? '') : ''
  const qr = $('login-qr')
  qr.hidden = type !== 'qrCode' || !/^data:image\/png;base64,/.test(data.qrImageBase64 ?? '')
  if (!qr.hidden && qr.src !== data.qrImageBase64) {
    qr.src = data.qrImageBase64
  }
  $('guard-form').hidden = type !== 'guardCodeNeeded'
  $('device-confirm').hidden = type !== 'deviceConfirmationNeeded'
}

async function startLogin(event) {
  event.preventDefault()
  const body = { method: loginMethod(), personaState: Number($('login-persona').value) }
  if (body.method === 'credentials') {
    body.accountName = $('login-user').value.trim()
    body.password = $('login-password').value
    if (!body.accountName || !body.password) {
      return
    }
  }
  try {
    await api('POST', '/steam/login', body)
    $('login-password').value = ''
    pollLogin()
  }
  catch (error) {
    if (error.status !== 401) {
      toast(format(messages.failed, error.message))
    }
  }
}

function loginInput(action, code) {
  return api('POST', '/steam/login/input', { action, code }).then(pollLogin, error => toast(format(messages.failed, error.message)))
}

// ---------------------------------------------------------------- 入口

function signOut() {
  sessionStorage.removeItem(TOKEN_KEY)
  clearInterval(refreshTimer)
  closeLogin()
  $('dashboard').hidden = true
  $('sign-out').hidden = true
  $('auth').hidden = false
}

async function signIn(token) {
  sessionStorage.setItem(TOKEN_KEY, token)
  try {
    await api('GET', '/status')
  }
  catch (error) {
    $('auth-error').textContent = error.status === 401 ? messages.badToken : format(messages.failed, error.message)
    $('auth-error').hidden = false
    return
  }
  $('auth-error').hidden = true
  $('auth').hidden = true
  $('dashboard').hidden = false
  $('sign-out').hidden = false
  await refresh()
  void loadLogs()
  clearInterval(refreshTimer)
  refreshTimer = setInterval(() => {
    if (!document.hidden) {
      void refresh()
    }
  }, 10000)
}

function bind() {
  $('auth-form').addEventListener('submit', (event) => {
    event.preventDefault()
    void signIn($('admin-token').value.trim())
    $('admin-token').value = ''
  })
  $('sign-out').addEventListener('click', signOut)
  $('login-open').addEventListener('click', openLogin)
  $('login-cancel').addEventListener('click', () => {
    void api('POST', '/steam/login/input', { action: 'cancel' }).catch(() => undefined)
    closeLogin()
  })
  for (const radio of document.querySelectorAll('input[name="login-method"]')) {
    radio.addEventListener('change', () => {
      $('credentials').hidden = loginMethod() !== 'credentials'
    })
  }
  $('login-form').addEventListener('submit', startLogin)
  $('guard-form').addEventListener('submit', (event) => {
    event.preventDefault()
    const code = $('guard-code').value.trim().toUpperCase()
    $('guard-code').value = ''
    if (code) {
      void loginInput('code', code)
    }
  })
  $('device-confirm-ok').addEventListener('click', () => void loginInput('confirm'))
  $('device-use-code').addEventListener('click', () => void loginInput('useCode'))
  $('sync-form').addEventListener('submit', (event) => {
    event.preventDefault()
    const passphrase = $('sync-passphrase').value
    $('sync-passphrase').value = ''
    void act(async () => {
      const result = await api('POST', '/sync/join', { passphrase })
      toast(result.success ? messages.joined : format(messages.failed, result.error))
    })
  })
  $('code-create').addEventListener('click', () => void act(async () => {
    const code = await api('POST', '/pairing-codes')
    const element = $('pairing-code')
    element.textContent = code.code
    element.title = time(code.expiresAt)
    element.hidden = false
  }))
  $('logs-refresh').addEventListener('click', () => void loadLogs())
}

applyMessages()
bind()
const saved = sessionStorage.getItem(TOKEN_KEY)
if (saved) {
  void signIn(saved)
}
else {
  $('auth').hidden = false
}
