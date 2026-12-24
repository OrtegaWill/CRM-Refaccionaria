// «Más opciones» del menú de subsecciones (diseño 2026-12): lo que no es pestaña se abre desde ese botón. Sin playwright, para
// poder probarlo en Node.

/** Los títulos que hay en «Más opciones» de la sección abierta (vacío si no tiene el botón). */
export async function opcionesDeMas(p) {
  const boton = p.locator('nav.subsecciones [data-mas-opciones]');
  if (!(await boton.count())) return [];
  await boton.first().click();
  await p.locator('[data-menu-mas]').waitFor({ timeout: 5000 });
  const titulos = await p
    .locator('[data-menu-mas] a')
    .evaluateAll((as) => as.map((a) => a.textContent.trim()));
  await p.keyboard.press('Escape');
  await p.waitForTimeout(200);
  return titulos;
}

const exacto = (t) => new RegExp(`^\\s*${t.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')}\\s*$`);

/** Abre una subsección por su pestaña o, si no está a la vista, desde «Más opciones». */
export async function abrirSubseccion(p, sub) {
  const pestana = p.locator('nav.subsecciones a:not([data-menu-mas] a)', { hasText: exacto(sub) });
  if ((await pestana.count()) && (await pestana.first().isVisible())) {
    await pestana.first().click();
    return;
  }
  const opcion = p.locator('[data-menu-mas] a', { hasText: exacto(sub) });
  for (
    let i = 0;
    i < 3 &&
    !(await opcion
      .first()
      .isVisible()
      .catch(() => false));
    i++
  ) {
    await p.keyboard.press('Escape');
    await p.locator('nav.subsecciones [data-mas-opciones]').first().click();
    await opcion
      .first()
      .waitFor({ timeout: 3000 })
      .catch(() => {});
  }
  await opcion.first().click();
}
