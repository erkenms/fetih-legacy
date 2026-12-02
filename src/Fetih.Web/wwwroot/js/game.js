// The player page: the status window's round tabs (the last one picked is remembered), its
// skill pages (three buttons pick the rows, six at a time, the hovered one in the info box),
// the bags beside it with a page per warehouse, and data-fill on whatever opens a dialog.

const statusWindow = document.querySelector('[data-status-window]')
if (statusWindow) {
  const show = (page) => {
    statusWindow.querySelectorAll('a.gw-tab').forEach((t) => t.classList.toggle('on', t.dataset.page === page))
    statusWindow.querySelectorAll('.gw-page').forEach((p) => (p.hidden = p.dataset.page !== page))
    localStorage.setItem('fetih.statusPage', page)
  }
  statusWindow.addEventListener('click', (e) => {
    const tab = e.target.closest('a.gw-tab')
    if (!tab) return
    e.preventDefault()
    show(tab.dataset.page)
  })
  const saved = localStorage.getItem('fetih.statusPage')
  show(statusWindow.querySelector(`a.gw-tab[data-page="${saved}"]`) ? saved : 'stats')
}

document.querySelectorAll('[data-skill-page]').forEach((page) => {
  const info = page.querySelector('[data-info-box]')
  const up = page.querySelector('.skill-up')
  const down = page.querySelector('.skill-down')
  let shown = page.dataset.first
  let first = 0
  const draw = () => {
    const rows = [...page.querySelectorAll('.skill-row')].filter((r) => r.dataset.page === shown)
    page.querySelectorAll('.skill-row').forEach((r) => (r.hidden = true))
    rows.slice(first, first + 6).forEach((r) => (r.hidden = false))
    page.querySelectorAll('.skill-button').forEach((b) => b.classList.toggle('on', b.dataset.show === shown))
    up.hidden = first === 0
    down.hidden = first + 6 >= rows.length
    info.textContent = rows[first]?.dataset.info ?? 'Yok'
  }
  page.addEventListener('click', (e) => {
    const button = e.target.closest('.skill-button')
    if (button) {
      shown = button.dataset.show
      first = 0
    } else if (e.target === up) first -= 6
    else if (e.target === down) first += 6
    else return
    draw()
  })
  page.addEventListener('mouseover', (e) => {
    const row = e.target.closest('.skill-row')
    if (row) info.textContent = row.dataset.info
  })
  draw()
})

document.querySelectorAll('[data-bags]').forEach((bags) => {
  bags.addEventListener('click', (e) => {
    const tab = e.target.closest('a[data-bag]')
    if (!tab) return
    e.preventDefault()
    bags.querySelectorAll('a[data-bag]').forEach((a) => a.classList.toggle('on', a === tab))
    bags.querySelectorAll('[data-bag-page]').forEach((p) => (p.hidden = p.dataset.bagPage !== tab.dataset.bag))
  })
})

// A window's slots 40 to a page, with arrows and "1/2" under them
document.querySelectorAll('[data-slot-window]').forEach((box) => {
  const pages = [...box.querySelectorAll('[data-slot-page]')]
  const label = box.querySelector('[data-slot-of]')
  let at = 0
  box.addEventListener('click', (e) => {
    const step = e.target.closest('[data-slot-step]')
    if (!step) return
    at = Math.min(pages.length - 1, Math.max(0, at + Number(step.dataset.slotStep)))
    pages.forEach((p, i) => (p.hidden = i !== at))
    label.textContent = `${at + 1}/${pages.length}`
  })
})

// data-fill='{"name": value}' on a dialog opener sets the dialog's inputs of that name and
// its [data-text=name] spans
document.addEventListener('click', (e) => {
  const opener = e.target.closest('[data-dialog][data-fill]')
  const dialog = opener && document.getElementById(opener.dataset.dialog)
  if (!dialog) return
  for (const [name, value] of Object.entries(JSON.parse(opener.dataset.fill))) {
    dialog.querySelectorAll(`[name="${name}"]`).forEach((input) => (input.value = value))
    dialog.querySelectorAll(`[data-text="${name}"]`).forEach((span) => (span.textContent = value))
  }
})

// The equipment page's figure turns through the client's 8 directions: drag sideways or use
// the arrow keys. The pictures come from /look/player.png with another dir.
document.querySelectorAll('[data-figure]').forEach((figure) => {
  const url = new URL(figure.src, location.href)
  let dir = Number(url.searchParams.get('dir') ?? 7)
  const src = (d) => (url.searchParams.set('dir', d), url.pathname + url.search)
  let loaded = false
  const preload = () => {
    if (loaded) return
    loaded = true
    for (let d = 0; d < 8; d++) new Image().src = src(d)
  }
  const turn = (by) => {
    dir = (dir + by + 8) % 8
    figure.src = src(dir)
  }
  let from = null
  figure.addEventListener('pointerenter', preload)
  figure.addEventListener('focus', preload)
  figure.addEventListener('pointerdown', (e) => {
    preload()
    from = e.clientX
    figure.setPointerCapture(e.pointerId)
  })
  figure.addEventListener('pointermove', (e) => {
    if (from === null) return
    const steps = Math.trunc((e.clientX - from) / 24)
    if (steps === 0) return
    from += steps * 24
    turn(steps)
  })
  const stop = () => (from = null)
  figure.addEventListener('pointerup', stop)
  figure.addEventListener('pointercancel', stop)
  figure.addEventListener('keydown', (e) => {
    if (e.key !== 'ArrowLeft' && e.key !== 'ArrowRight') return
    e.preventDefault()
    turn(e.key === 'ArrowRight' ? 1 : -1)
  })
})
