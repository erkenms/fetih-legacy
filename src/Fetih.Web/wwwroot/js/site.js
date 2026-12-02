// The only script every page loads, beside htmx. It wires:
//   <button data-dialog="id">     opens <dialog id="id">; <dialog class="open"> opens on load
//   <form data-confirm="Sure?">   asks with confirm() before it posts; so does a submit button
//   .picker list buttons          fill the picker's hidden input (see Pages/Shared/Pickers)
//   <item-icon>                   shows its .tip in the game's tip frame beside it on hover
//   [data-clock="ms"]             the server's wall time, ticking (HH:mm:ss, or HH:mm with data-short)
//   [data-until="ms"]             a countdown to that moment (h:mm:ss)

document.addEventListener('click', (e) => {
  document.querySelectorAll('.picker-list').forEach((list) => {
    if (!list.parentElement.contains(e.target)) list.replaceChildren()
  })
  const opener = e.target.closest('[data-dialog]')
  if (opener) {
    document.getElementById(opener.dataset.dialog)?.showModal()
    return
  }
  if (e.target.closest('[data-close]')) {
    e.target.closest('dialog')?.close()
    return
  }
  const option = e.target.closest('.picker-list button[data-value]')
  if (option) {
    const picker = option.closest('.picker')
    picker.querySelector('input[type=hidden]').value = option.dataset.value
    picker.querySelector('input[type=search]').value = option.dataset.label
    option.parentElement.replaceChildren()
  }
})

document.addEventListener('submit', (e) => {
  const message = e.submitter?.dataset.confirm ?? e.target.dataset.confirm
  if (message && !confirm(message)) e.preventDefault()
})

document.querySelectorAll('dialog.open').forEach((d) => d.showModal())

const gameTip = document.createElement('div')
gameTip.className = 'game-tip'
gameTip.hidden = true
document.body.append(gameTip)

// The client puts its item tip 30px right of and below the mouse ([MouseTip] in ini/Info.ini),
// on the other side when it would leave the screen
const placeTip = (e) => {
  const x = e.clientX + 30 + gameTip.offsetWidth > innerWidth ? e.clientX - 30 - gameTip.offsetWidth : e.clientX + 30
  const y = e.clientY + 30 + gameTip.offsetHeight > innerHeight ? innerHeight - gameTip.offsetHeight : e.clientY + 30
  gameTip.style.left = Math.max(0, x) + 'px'
  gameTip.style.top = Math.max(0, y) + 'px'
}

document.addEventListener('mouseover', (e) => {
  const tip = e.target.closest('.item-icon')?.querySelector('.tip')
  if (!tip) {
    gameTip.hidden = true
    return
  }
  gameTip.innerHTML = tip.innerHTML
  gameTip.hidden = false
  placeTip(e)
})

document.addEventListener('mousemove', (e) => {
  if (!gameTip.hidden) placeTip(e)
})

// Each clock keeps how far the server's time was from ours when it came, so one htmx swaps in
// later starts from the server again
const pad = (n) => String(n).padStart(2, '0')
const tick = () => {
  document.querySelectorAll('[data-clock]').forEach((el) => {
    el.skew ??= Number(el.dataset.clock) - Date.now()
    const t = new Date(Date.now() + el.skew)
    const hm = `${pad(t.getUTCHours())}:${pad(t.getUTCMinutes())}`
    el.textContent = 'short' in el.dataset ? hm : `${hm}:${pad(t.getUTCSeconds())}`
  })
  document.querySelectorAll('[data-until]').forEach((el) => {
    const left = Math.max(0, Math.round((Number(el.dataset.until) - Date.now()) / 1000))
    const h = Math.floor(left / 3600)
    const m = Math.floor(left / 60) % 60
    el.textContent = (h > 0 ? `${h}:${pad(m)}` : `${m}`) + `:${pad(left % 60)}`
  })
}
tick()
setInterval(tick, 1000)
