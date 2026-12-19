// Animation d'apparition des titres + menu mobile
(() => {
  const els = document.querySelectorAll('.fx');
  if ('IntersectionObserver' in window) {
    const io = new IntersectionObserver((entries) => entries.forEach((e) => {
      if (e.isIntersecting) { e.target.classList.add('in'); io.unobserve(e.target); }
    }));
    els.forEach((el) => io.observe(el));
  } else els.forEach((el) => el.classList.add('in'));

  const btn = document.querySelector('.burger'), menu = document.getElementById('menu-mobile');
  if (btn && menu) {
    const set = (open) => { btn.setAttribute('aria-expanded', open); menu.hidden = !open; };
    btn.addEventListener('click', () => set(menu.hidden));
    menu.addEventListener('click', (e) => { if (e.target.closest('a')) set(false); });
    document.addEventListener('keydown', (e) => { if (e.key === 'Escape') set(false); });
  }
})();
