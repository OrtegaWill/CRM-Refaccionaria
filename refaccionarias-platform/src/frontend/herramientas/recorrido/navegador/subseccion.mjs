// IT-898: buscar una subsección como pestaña o dentro de «Más opciones» sin carrera con lo que carga después.
// Sin dependencias, para poder probarla en Node con un `p` de mentira (ver `subseccion.prueba.mjs`).

/** Abre «Más opciones» (si la sección lo tiene) y espera a que se vea su lista. Devuelve si lo hay. */
export async function abrirMas(p) {
  const mas = p.locator('[data-mas-opciones]').first();
  if (!(await mas.count())) return false;
  if ((await mas.getAttribute('aria-expanded')) !== 'true') await mas.click();
  await p.locator('[data-menu-mas]').waitFor();
  return true;
}

/**
 * El enlace de `subseccion`, como pestaña o dentro de «Más opciones». Una subsección puede aparecer después de que se vea
 * la barra (por ejemplo «Por seguir», cuando responden las fuentes de CRM): se vuelve a mirar cada `pausa` ms hasta
 * `tope`, primero las pestañas y luego «Más». Si no aparece, falla con un mensaje que dice dónde se buscó.
 */
export async function buscarSubseccion(
  p,
  subseccion,
  { tope = 15_000, pausa = 250, ahora = () => Date.now() } = {},
) {
  const fin = ahora() + tope;
  for (;;) {
    const pestana = p.locator('nav.subsecciones a:not([data-menu-mas] a)', { hasText: subseccion });
    if (await pestana.count()) return pestana.first();
    if (await abrirMas(p)) {
      const enMas = p.locator('[data-menu-mas] a', { hasText: subseccion });
      if (await enMas.count()) return enMas.first();
    }
    if (ahora() >= fin) {
      throw new Error(
        `«${subseccion}» no apareció en ${tope} ms ni como pestaña ni en «Más opciones»`,
      );
    }
    await p.waitForTimeout(pausa);
  }
}
