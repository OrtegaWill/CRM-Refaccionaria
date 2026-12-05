import { TestBed } from '@angular/core/testing';
import { CapturaServicio, SesionServicio } from '@nucleo';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  boton,
  campoPorEtiqueta,
  capa,
  conSesion,
  escribir,
  limpiar,
  responderPermisos,
  respuestaDeInicio,
} from '../../pruebas/aplicacion';
import {
  CON_AUTORIZACION,
  INV,
  PRESENTADOR_REAL,
  atender428,
  responderAlmacenes,
  solicitud428,
} from '../../pruebas/inv';
import { configurarConRuta, pagina, permisos } from '../../pruebas/ter-cat';
import { ConteoDetalle } from './conteo-detalle';

const URL = `${INV}/conteos/ct-1?pagina=1&tamano=100`;
const L1 = {
  id: 'l-1',
  conceptoId: 'c-1',
  codigo: 'COD-001',
  nombre: 'Concepto de prueba uno',
  ubicacionId: null,
  cantidadContada: null,
};
const L2 = {
  ...L1,
  id: 'l-2',
  conceptoId: 'c-2',
  codigo: 'COD-002',
  nombre: 'Concepto de prueba dos',
};
const base = {
  id: 'ct-1',
  folio: 'CT-0001',
  almacenId: 'al-1',
  tipo: 'completo',
  alcance: { ubicacionId: null, conceptoIds: null },
  estado: 'abierto',
  abiertoPor: { id: 'u-1', nombre: 'Usuaria de prueba' },
  abiertoEn: '2026-12-01T10:00:00-06:00',
  cerradoPor: null,
  cerradoEn: null,
  autorizadoPor: null,
  autorizadoEn: null,
  ajusteId: null,
  version: 3,
  pagina: 1,
  tamano: 100,
  totalLineas: 2,
  lineas: [L1, L2],
};
const cerrado = {
  ...base,
  estado: 'cerrado',
  version: 4,
  cerradoPor: { id: 'u-1', nombre: 'Usuaria de prueba' },
  cerradoEn: '2026-12-01T12:00:00-06:00',
  lineas: [
    { ...L1, cantidadContada: 8, existenciaFoto: 10, movimientosDurante: 0, diferencia: -2 },
    {
      ...L2,
      cantidadContada: null,
      noContado: true,
      existenciaFoto: 5,
      movimientosDurante: null,
      diferencia: null,
    },
    {
      ...L1,
      id: 'l-3',
      conceptoId: 'c-3',
      codigo: 'COD-003',
      nombre: 'Concepto de prueba tres',
      cantidadContada: 7,
      existenciaFoto: 5,
      movimientosDurante: 0,
      diferencia: 2,
    },
  ],
};
const TODOS = ['inv.conteo.ejecutar', 'inv.ajuste.autorizar', 'inv.existencia.consultar'];

async function montar(conteo: object = base, p = TODOS, con428 = false) {
  const ctl = con428
    ? configurarConRuta('ct-1', CON_AUTORIZACION, [PRESENTADOR_REAL])
    : configurarConRuta('ct-1');
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(ConteoDetalle);
  f.detectChanges();
  responderAlmacenes(ctl);
  ctl.expectOne(URL).flush(conteo);
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

/** «Autorizar diferencias»: la pantalla lee el conteo completo y después pregunta. */
async function pedirAutorizar(m: Awaited<ReturnType<typeof montar>>, conteo: object = cerrado) {
  (m.el.querySelector('[data-autorizar]') as HTMLButtonElement).click();
  await asentar(m.f);
  m.ctl.expectOne(URL).flush(conteo);
  await asentar(m.f);
}

/** Una lectura del lector (o una cantidad escrita, que reemplaza el total) y «Agregar a la captura». */
async function capturar(m: Awaited<ReturnType<typeof montar>>, codigo: string, cantidad?: string) {
  escribir(campoPorEtiqueta(m.el, 'Código de barras'), codigo);
  escribir(campoPorEtiqueta(m.el, 'Cantidad contada'), cantidad ?? '');
  boton(m.el, 'Agregar a la captura')?.click();
  await asentar(m.f);
}

describe('Conteo: captura, cierre y autorización (IT-030; SPEC-INV-002 §5.1, AC-INV-07, DEC-127)', () => {
  afterEach(limpiar);

  it('criterio 4: abierto es a ciegas; no muestra existencia esperada ni diferencia aunque la respuesta los trajera', async () => {
    const m = await montar({
      ...base,
      lineas: [{ ...L1, existenciaFoto: 777, movimientosDurante: 3, diferencia: -4 }, L2],
    });
    const t = m.el.textContent ?? '';
    expect(t).toContain('Conteo a ciegas');
    expect(t).not.toContain('777');
    expect(t).not.toContain('Existencia al abrir');
    expect(t).not.toContain('Diferencia');
  });

  it('criterio 5: lo no capturado se ve «Sin contar», nunca como cero', async () => {
    const m = await montar();
    const celdas = Array.from(m.el.querySelectorAll('[data-contado]')).map((c) =>
      c.textContent?.trim(),
    );
    expect(celdas).toEqual(['Sin contar', 'Sin contar']);
  });

  it('criterio 5: cerrado, lo no contado queda «Sin contar» y su diferencia es un guion, no cero', async () => {
    const m = await montar(cerrado);
    const filas = Array.from(m.el.querySelectorAll('[data-linea]'));
    expect(filas[1].querySelector('[data-contado]')?.textContent?.trim()).toBe('Sin contar');
    expect(filas[1].querySelector('[data-diferencia]')?.textContent?.trim()).toBe('—');
    expect(filas[0].querySelector('[data-diferencia]')?.textContent?.trim()).toBe('-2');
    expect(filas[2].querySelector('[data-diferencia]')?.textContent?.trim()).toBe('+2');
    expect(m.el.textContent).toContain('Existencia al abrir');
  });

  it('criterio 5 (mutación): guardar manda solo lo capturado; lo no contado no viaja, ni como cero', async () => {
    const m = await montar();
    await capturar(m, 'cod-001', '4');
    expect(m.el.querySelector('[data-pendientes]')?.textContent).toContain(
      'Concepto de prueba uno',
    );
    boton(m.el, 'Guardar captura')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${INV}/conteos/ct-1/capturar`);
    expect(q.request.method).toBe('POST');
    expect(q.request.body).toEqual({ lineas: [{ conceptoId: 'c-1', cantidad: 4 }], version: 3 });
    expect(JSON.stringify(q.request.body)).not.toContain('c-2');
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush(base);
    await asentar(m.f);
    m.ctl
      .expectOne(URL)
      .flush({ ...base, version: 4, lineas: [{ ...L1, cantidadContada: 4 }, L2] });
    await asentar(m.f);
    const celdas = Array.from(m.el.querySelectorAll('[data-contado]')).map((c) =>
      c.textContent?.trim(),
    );
    expect(celdas).toEqual(['4', 'Sin contar']);
  });

  it('AC-INV-10, CP-INV-69 (H-46): cerrado rotula «Movimientos hasta la captura» y la línea sin contar no muestra movimientos ni diferencia', async () => {
    const m = await montar(cerrado);
    const encabezados = Array.from(m.el.querySelectorAll('[data-lineas] th')).map((t) =>
      t.textContent?.trim(),
    );
    expect(encabezados).toContain('Movimientos hasta la captura');
    expect(m.el.textContent).not.toContain('Movimientos durante');
    const filas = Array.from(m.el.querySelectorAll('[data-linea]'));
    expect(filas[0].querySelector('[data-movimientos]')?.textContent?.trim()).toBe('0');
    expect(filas[1].querySelector('[data-movimientos]')?.textContent?.trim()).toBe('—');
    expect(filas[1].querySelector('[data-diferencia]')?.textContent?.trim()).toBe('—');
  });

  it('H-46: un conteo cancelado con una captura sin corte ni diferencia muestra guiones, no ceros', async () => {
    const m = await montar({
      ...cerrado,
      estado: 'cancelado',
      lineas: [{ ...L1, cantidadContada: 8, existenciaFoto: 10 }],
    });
    expect(m.el.querySelector('[data-movimientos]')?.textContent?.trim()).toBe('—');
    expect(m.el.querySelector('[data-diferencia]')?.textContent?.trim()).toBe('—');
  });

  it('H-46, DEC-226 C1 y C2: la captura pide contar y guardar cada producto de una vez', async () => {
    const m = await montar();
    expect(m.el.querySelector('[data-ayuda-captura]')?.textContent).toContain(
      'Cuenta cada producto completo y guárdalo de una vez',
    );
  });

  it('CP-INV-76 (H-46): 422 recaptura_requerida nombra las líneas, no cierra, lleva al lector y permite recapturar y cerrar', async () => {
    const m = await montar({ ...base, lineas: [{ ...L1, cantidadContada: 8 }, L2] });
    boton(m.el, 'Cerrar conteo')?.click();
    await asentar(m.f);
    expect(capa()?.textContent).toContain('entre la apertura y la captura de cada línea');
    boton(capa() as HTMLElement, 'Cerrar conteo')?.click();
    await asentar(m.f);
    m.ctl.expectOne(`${INV}/conteos/ct-1/cerrar`).flush(
      {
        codigo: 'inv.conteo.recaptura_requerida',
        lineas: [{ lineaId: 'l-1', conceptoId: 'c-1', codigo: 'COD-001' }],
      },
      { status: 422, statusText: 'x' },
    );
    await asentar(m.f);
    await new Promise((r) => setTimeout(r));
    const aviso = m.el.querySelector('[data-error-accion]') as HTMLElement;
    expect(aviso.textContent).toContain('El conteo no se cerró');
    expect(aviso.querySelector('[data-recaptura]')?.textContent).toContain('COD-001');
    expect(aviso.textContent).toContain('escribe la cantidad total contada');
    expect(aviso.textContent).toContain('cancela el conteo');
    expect(m.el.querySelector('[data-captura]')).not.toBeNull();
    expect(document.activeElement).toBe(campoPorEtiqueta(m.el, 'Código de barras'));
    expect((await violacionesAxe(m.el)).length).toBe(0);
    await capturar(m, 'COD-001', '8');
    boton(m.el, 'Guardar captura')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${INV}/conteos/ct-1/capturar`);
    expect(q.request.body).toEqual({ lineas: [{ conceptoId: 'c-1', cantidad: 8 }], version: 3 });
    q.flush(base);
    await asentar(m.f);
    m.ctl
      .expectOne(URL)
      .flush({ ...base, version: 4, lineas: [{ ...L1, cantidadContada: 8 }, L2] });
    await asentar(m.f);
    expect(m.el.querySelector('[data-recaptura]')).toBeNull();
    boton(m.el, 'Cerrar conteo')?.click();
    await asentar(m.f);
    boton(capa() as HTMLElement, 'Cerrar conteo')?.click();
    await asentar(m.f);
    expect(m.ctl.expectOne(`${INV}/conteos/ct-1/cerrar`).request.body).toEqual({ version: 4 });
  });

  it('un cero contado de verdad se escribe y se envía como 0; una cantidad mal escrita no se acepta', async () => {
    const m = await montar();
    await capturar(m, 'COD-002', 'abc');
    expect(m.el.textContent).toContain('Escribe una cantidad válida');
    expect(m.el.querySelectorAll('[data-pendiente]').length).toBe(0);
    await capturar(m, 'COD-002', '0');
    boton(m.el, 'Guardar captura')?.click();
    await asentar(m.f);
    expect(m.ctl.expectOne(`${INV}/conteos/ct-1/capturar`).request.body).toEqual({
      lineas: [{ conceptoId: 'c-2', cantidad: 0 }],
      version: 3,
    });
  });

  it('criterio 8 (mutación): reenviar la misma captura tras un corte usa la misma Idempotency-Key y el mismo cuerpo', async () => {
    const m = await montar();
    await capturar(m, 'COD-001', '4');
    boton(m.el, 'Guardar captura')?.click();
    await asentar(m.f);
    const q1 = m.ctl.expectOne(`${INV}/conteos/ct-1/capturar`);
    const k1 = q1.request.headers.get('Idempotency-Key');
    q1.error(new ProgressEvent('error'));
    await asentar(m.f);
    expect(m.el.querySelector('[data-por-confirmar]')?.textContent).toContain(
      'No sabemos si se guardó',
    );
    boton(m.el, 'Reintentar')?.click();
    await asentar(m.f);
    const q2 = m.ctl.expectOne(`${INV}/conteos/ct-1/capturar`);
    expect(q2.request.headers.get('Idempotency-Key')).toBe(k1);
    expect(q2.request.body).toEqual(q1.request.body);
    q2.error(new ProgressEvent('error')); // vuelve a perderse
    await asentar(m.f);
    expect(m.el.querySelector('[data-por-confirmar]')).not.toBeNull();
    boton(m.el, 'Reintentar')?.click();
    await asentar(m.f);
    const q3 = m.ctl.expectOne(`${INV}/conteos/ct-1/capturar`);
    expect(q3.request.headers.get('Idempotency-Key')).toBe(k1);
    q3.flush(base);
    await asentar(m.f);
    m.ctl
      .expectOne(URL)
      .flush({ ...base, version: 4, lineas: [{ ...L1, cantidadContada: 4 }, L2] });
    await asentar(m.f);
    expect(m.el.querySelector('[data-por-confirmar]')).toBeNull();
    // Otra captura, ya sin nada por confirmar: clave nueva.
    await capturar(m, 'COD-002', '1');
    boton(m.el, 'Guardar captura')?.click();
    await asentar(m.f);
    expect(
      m.ctl.expectOne(`${INV}/conteos/ct-1/capturar`).request.headers.get('Idempotency-Key'),
    ).not.toBe(k1);
  });

  /** A suma 2 sobre 5 (total 7); la respuesta se pierde aunque el servidor guardó 7 (versión 4). */
  async function respuestaPerdida() {
    const m = await montar({ ...base, lineas: [{ ...L1, cantidadContada: 5 }, L2] });
    await capturar(m, 'COD-001');
    await capturar(m, 'COD-001');
    boton(m.el, 'Guardar captura')?.click();
    await asentar(m.f);
    const q1 = m.ctl.expectOne(`${INV}/conteos/ct-1/capturar`);
    expect(q1.request.body).toEqual({ lineas: [{ conceptoId: 'c-1', cantidad: 7 }], version: 3 });
    const clave = q1.request.headers.get('Idempotency-Key');
    q1.error(new ProgressEvent('error'));
    await asentar(m.f);
    return { m, clave };
  }

  it('respuesta perdida, caso A: la persona recarga; lo congelado no se recalcula, no deja cerrar ni guardar, y el servidor termina en 7', async () => {
    const { m, clave } = await respuestaPerdida();
    expect(m.el.querySelector('[data-por-confirmar]')?.textContent).toContain(
      'No sabemos si se guardó',
    );
    expect(
      (m.el.querySelector('[data-guardar]') as HTMLButtonElement | null)?.disabled ?? true,
    ).toBe(true);
    expect((m.el.querySelector('[data-cerrar]') as HTMLButtonElement).disabled).toBe(true);
    expect((m.el.querySelector('[data-cancelar]') as HTMLButtonElement).disabled).toBe(true);
    // Busca (una lectura): el servidor ya tiene 7, pero lo congelado no se toca ni vuelve a «por guardar».
    escribir(m.el.querySelector('ui-busqueda input'), 'COD');
    await new Promise((r) => setTimeout(r, 400));
    await asentar(m.f);
    m.ctl
      .expectOne(`${INV}/conteos/ct-1?pagina=1&tamano=100&q=COD`)
      .flush({ ...base, version: 4, lineas: [{ ...L1, cantidadContada: 7 }] });
    await asentar(m.f);
    expect(m.el.querySelectorAll('[data-pendiente]').length).toBe(0);
    expect(m.el.querySelector('[data-por-confirmar]')).not.toBeNull();
    // Reintenta: el MISMO envío (cuerpo, versión y clave); el servidor devuelve lo guardado.
    boton(m.el, 'Reintentar')?.click();
    await asentar(m.f);
    const q2 = m.ctl.expectOne(`${INV}/conteos/ct-1/capturar`);
    expect(q2.request.body).toEqual({ lineas: [{ conceptoId: 'c-1', cantidad: 7 }], version: 3 });
    expect(q2.request.headers.get('Idempotency-Key')).toBe(clave);
    q2.flush({ ...base, version: 4 });
    await asentar(m.f);
    m.ctl
      .expectOne(`${INV}/conteos/ct-1?pagina=1&tamano=100&q=COD`)
      .flush({ ...base, version: 4, lineas: [{ ...L1, cantidadContada: 7 }] });
    await asentar(m.f);
    expect(m.el.querySelector('[data-por-confirmar]')).toBeNull();
    expect(m.el.querySelectorAll('[data-pendiente]').length).toBe(0);
    // El servidor recibió un solo envío de 7: no hay un 9 ni un 10.
    m.ctl.expectNone(`${INV}/conteos/ct-1/capturar`);
  });

  it('respuesta perdida, reintento 403, permiso restituido y reintento 2xx: el mismo envío, el servidor termina en 7', async () => {
    const { m, clave } = await respuestaPerdida();
    boton(m.el, 'Reintentar')?.click();
    await asentar(m.f);
    const q2 = m.ctl.expectOne(`${INV}/conteos/ct-1/capturar`);
    // El 403 del reintento sale del canal antes de mirar la clave: no dice nada del envío original.
    q2.flush({ codigo: 'core.permiso.denegado' }, { status: 403, statusText: 'x' });
    await asentar(m.f);
    expect(m.el.querySelector('[data-por-confirmar]')).not.toBeNull();
    expect((m.el.querySelector('[data-cerrar]') as HTMLButtonElement).disabled).toBe(true);
    boton(m.el, 'Reintentar')?.click();
    await asentar(m.f);
    const q3 = m.ctl.expectOne(`${INV}/conteos/ct-1/capturar`);
    expect(q3.request.body).toEqual({ lineas: [{ conceptoId: 'c-1', cantidad: 7 }], version: 3 });
    expect(q3.request.headers.get('Idempotency-Key')).toBe(clave);
    expect(q2.request.headers.get('Idempotency-Key')).toBe(clave);
    q3.flush({ ...base, version: 4 });
    await asentar(m.f);
    m.ctl
      .expectOne(URL)
      .flush({ ...base, version: 4, lineas: [{ ...L1, cantidadContada: 7 }, L2] });
    await asentar(m.f);
    expect(m.el.querySelector('[data-por-confirmar]')).toBeNull();
    m.ctl.expectNone(`${INV}/conteos/ct-1/capturar`);
  });

  it('respuesta perdida y el reintento recibe 409 en_proceso: el original sigue corriendo; sigue por confirmar', async () => {
    const { m } = await respuestaPerdida();
    boton(m.el, 'Reintentar')?.click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${INV}/conteos/ct-1/capturar`)
      .flush({ codigo: 'core.idempotencia.en_proceso' }, { status: 409, statusText: 'x' });
    await asentar(m.f);
    expect(m.el.querySelector('[data-por-confirmar]')).not.toBeNull();
    expect(m.el.querySelectorAll('[data-pendiente]').length).toBe(0);
  });

  it('respuesta perdida, caso B: la persona escanea otra pieza; no sale nada nuevo hasta confirmar y el servidor termina en 8', async () => {
    const { m, clave } = await respuestaPerdida();
    await capturar(m, 'COD-001'); // una pieza más, como pendiente nuevo y aparte
    expect(m.el.querySelector('[data-intencion]')?.textContent).toContain('Sumar 1');
    expect((m.el.querySelector('[data-guardar]') as HTMLButtonElement).disabled).toBe(true);
    boton(m.el, 'Guardar captura')?.click();
    await asentar(m.f);
    m.ctl.expectNone(`${INV}/conteos/ct-1/capturar`);
    boton(m.el, 'Reintentar')?.click();
    await asentar(m.f);
    const q2 = m.ctl.expectOne(`${INV}/conteos/ct-1/capturar`);
    expect(q2.request.body).toEqual({ lineas: [{ conceptoId: 'c-1', cantidad: 7 }], version: 3 });
    expect(q2.request.headers.get('Idempotency-Key')).toBe(clave);
    q2.flush({ ...base, version: 4 });
    await asentar(m.f);
    // La lectura nueva (7) es la base de lo nuevo: 7 + 1 = 8, no 6 ni 10.
    m.ctl
      .expectOne(URL)
      .flush({ ...base, version: 4, lineas: [{ ...L1, cantidadContada: 7 }, L2] });
    await asentar(m.f);
    expect((m.el.querySelector('[data-total-pendiente]') as HTMLInputElement).value).toBe('8');
    boton(m.el, 'Guardar captura')?.click();
    await asentar(m.f);
    const q3 = m.ctl.expectOne(`${INV}/conteos/ct-1/capturar`);
    expect(q3.request.body).toEqual({ lineas: [{ conceptoId: 'c-1', cantidad: 8 }], version: 4 });
    expect(q3.request.headers.get('Idempotency-Key')).not.toBe(clave);
  });

  it('respuesta perdida y, al reintentar, 409: no se aplicó; lo congelado vuelve a ser pendiente y se une a lo nuevo', async () => {
    const { m } = await respuestaPerdida();
    await capturar(m, 'COD-001');
    boton(m.el, 'Reintentar')?.click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${INV}/conteos/ct-1/capturar`)
      .flush({ codigo: 'core.version_obsoleta' }, { status: 409, statusText: 'x' });
    await asentar(m.f);
    // Otra persona dejó 9; se relee: lo sumado (2 + 1) se recalcula sobre 9.
    m.ctl
      .expectOne(`${INV}/conteos/ct-1?pagina=1&tamano=5&q=COD-001`)
      .flush({ ...base, version: 5, lineas: [{ ...L1, cantidadContada: 9 }] });
    await asentar(m.f);
    m.ctl
      .expectOne(URL)
      .flush({ ...base, version: 5, lineas: [{ ...L1, cantidadContada: 9 }, L2] });
    await asentar(m.f);
    expect(m.el.querySelector('[data-por-confirmar]')).toBeNull();
    expect(m.el.querySelector('[data-intencion]')?.textContent).toContain('Sumar 3');
    expect((m.el.querySelector('[data-total-pendiente]') as HTMLInputElement).value).toBe('12');
    expect(m.el.querySelector('[data-error-accion]')?.textContent).toContain(
      'Otra persona guardó cambios',
    );
  });

  it('DEC-129 punto 10: cada lectura suma una pieza; escribir una cantidad la reemplaza; se ve el total que se guarda', async () => {
    const m = await montar({ ...base, lineas: [{ ...L1, cantidadContada: 4 }, L2] });
    for (let i = 0; i < 3; i++) await capturar(m, 'cod-001');
    // Parte de lo contado antes (4) y suma tres lecturas.
    expect(m.el.querySelector('[data-aviso-captura]')?.textContent).toContain('total a guardar 7');
    expect(m.el.querySelector('[data-total-aviso]')?.textContent).toContain(
      'reemplazan lo contado antes',
    );
    expect((m.el.querySelector('[data-total-pendiente]') as HTMLInputElement).value).toBe('7');
    await capturar(m, 'COD-001', '10');
    expect((m.el.querySelector('[data-total-pendiente]') as HTMLInputElement).value).toBe('10');
    expect(m.el.querySelectorAll('[data-pendiente]').length).toBe(1);
    const t = m.el.querySelector('[data-total-pendiente]') as HTMLInputElement;
    t.value = '9';
    t.dispatchEvent(new Event('change'));
    await asentar(m.f);
    boton(m.el, 'Guardar captura')?.click();
    await asentar(m.f);
    expect(m.ctl.expectOne(`${INV}/conteos/ct-1/capturar`).request.body).toEqual({
      lineas: [{ conceptoId: 'c-1', cantidad: 9 }],
      version: 3,
    });
  });

  it('un código que no está en la página se busca en el conteo con q, sin pedir el catálogo', async () => {
    const m = await montar();
    escribir(campoPorEtiqueta(m.el, 'Código de barras'), '7501234');
    boton(m.el, 'Agregar a la captura')?.click();
    await asentar(m.f);
    m.ctl.expectOne(`${INV}/conteos/ct-1?pagina=1&tamano=5&q=7501234`).flush({
      ...base,
      lineas: [
        {
          ...L1,
          id: 'l-9',
          conceptoId: 'c-9',
          codigo: 'COD-009',
          nombre: 'Hallazgo en el conteo',
        },
      ],
    });
    await asentar(m.f);
    expect(m.el.querySelector('[data-pendiente]')?.textContent).toContain('Hallazgo en el conteo');
    m.ctl.expectNone((r) => r.url.startsWith(`${API}/cat/`));
  });

  it('un producto que no está en el conteo se busca en el catálogo solo con permiso; sin permiso se dice', async () => {
    const m = await montar(base, [...TODOS, 'cat.producto.consultar']);
    escribir(campoPorEtiqueta(m.el, 'Código de barras'), 'ZZ-9');
    boton(m.el, 'Agregar a la captura')?.click();
    await asentar(m.f);
    m.ctl.expectOne(`${INV}/conteos/ct-1?pagina=1&tamano=5&q=ZZ-9`).flush({ ...base, lineas: [] });
    await asentar(m.f);
    m.ctl
      .expectOne(`${API}/cat/conceptos?pagina=1&tamano=5&codigo=ZZ-9`)
      .flush(pagina([{ id: 'c-9', codigo: 'ZZ-9', nombre: 'Hallazgo de prueba', codigos: [] }], 5));
    await asentar(m.f);
    expect(m.el.querySelector('[data-pendiente]')?.textContent).toContain('Hallazgo de prueba');
    limpiar();
    TestBed.resetTestingModule();
    const s = await montar();
    escribir(campoPorEtiqueta(s.el, 'Código de barras'), 'ZZ-9');
    boton(s.el, 'Agregar a la captura')?.click();
    await asentar(s.f);
    s.ctl.expectOne(`${INV}/conteos/ct-1?pagina=1&tamano=5&q=ZZ-9`).flush({ ...base, lineas: [] });
    await asentar(s.f);
    expect(s.el.textContent).toContain('No se encontró ese código');
    s.ctl.expectNone((r) => r.url.startsWith(`${API}/cat/`));
  });

  it('cerrar: pide confirmación, manda version y no se puede con capturas sin guardar', async () => {
    const m = await montar();
    await capturar(m, 'COD-001', '4');
    expect((m.el.querySelector('[data-cerrar]') as HTMLButtonElement).disabled).toBe(true);
    expect(m.el.querySelector('[data-ayuda-cerrar]')).not.toBeNull();
    limpiar();
    TestBed.resetTestingModule();
    const n = await montar();
    (n.el.querySelector('[data-cerrar]') as HTMLButtonElement).click();
    await asentar(n.f);
    boton(capa(), 'Cerrar conteo')?.click();
    await asentar(n.f);
    const q = n.ctl.expectOne(`${INV}/conteos/ct-1/cerrar`);
    expect(q.request.body).toEqual({ version: 3 });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush({ codigo: 'inv.conteo.sin_capturas' }, { status: 422, statusText: 'x' });
    await asentar(n.f);
    expect(n.el.querySelector('[data-error-accion]')?.textContent).toContain('sin ninguna captura');
  });

  it('autorizar todas: sin lineaIds; autorizar algunas: solo esas; muestra el ajuste generado', async () => {
    const m = await montar(cerrado);
    await pedirAutorizar(m);
    boton(capa(), 'Autorizar diferencias')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${INV}/conteos/ct-1/autorizar`);
    expect(q.request.body).toEqual({ version: 4 });
    q.flush({
      ...cerrado,
      estado: 'autorizado',
      version: 5,
      ajuste: { id: 'aj-1', folio: 'AJ-0001' },
    });
    await asentar(m.f);
    m.ctl.expectOne(URL).flush({ ...cerrado, estado: 'autorizado', version: 5 });
    await asentar(m.f);
    expect(m.el.querySelector('[data-ajuste]')?.textContent).toContain('AJ-0001');

    limpiar();
    TestBed.resetTestingModule();
    const n = await montar(cerrado);
    (n.el.querySelectorAll('[data-autorizar-linea]')[1] as HTMLInputElement).click();
    await asentar(n.f);
    await pedirAutorizar(n);
    const c = campoPorEtiqueta(capa(), 'Motivo');
    escribir(c, 'revisado');
    boton(capa(), 'Autorizar diferencias')?.click();
    await asentar(n.f);
    expect(n.ctl.expectOne(`${INV}/conteos/ct-1/autorizar`).request.body).toEqual({
      lineaIds: ['l-1'],
      motivo: 'revisado',
      version: 4,
    });
  });

  it('428 por límite de autorización del conteo: reenvía con autorizacionId y la MISMA clave', async () => {
    const m = await montar(cerrado, TODOS, true);
    await pedirAutorizar(m);
    boton(capa(), 'Autorizar diferencias')?.click();
    await asentar(m.f);
    const r = await atender428(
      m.ctl,
      `${INV}/conteos/ct-1/autorizar`,
      solicitud428('inv.ajuste.autorizar', 2),
    );
    expect(r.reenvio.request.body).toEqual({ version: 4, autorizacionId: 'sol-1' });
    expect(r.reenvio.request.headers.get('Idempotency-Key')).toBe(r.clave);
    r.reenvio.flush({
      ...cerrado,
      estado: 'autorizado',
      version: 5,
      ajuste: { id: 'aj-1', folio: 'AJ-0001' },
    });
    await asentar(m.f);
    m.ctl.expectOne(URL).flush({ ...cerrado, estado: 'autorizado', version: 5 });
    await asentar(m.f);
    expect(m.el.querySelector('[data-ajuste]')?.textContent).toContain('AJ-0001');
  });

  it('buscar en el conteo pide q y vuelve a la página 1', async () => {
    const m = await montar();
    escribir(m.el.querySelector('ui-busqueda input'), 'tuerca');
    await new Promise((r) => setTimeout(r, 400));
    await asentar(m.f);
    m.ctl.expectOne(`${INV}/conteos/ct-1?pagina=1&tamano=100&q=tuerca`).flush(base);
  });

  it('IT-029/IT-030: una captura sin guardar se registra y no pasa a la siguiente persona al salir', async () => {
    const m = await montar();
    await capturar(m, 'COD-001', '4');
    expect(TestBed.inject(CapturaServicio).hay()).toBe(true);
    TestBed.inject(SesionServicio).cerrarLocal('usuario');
    await asentar(m.f);
    expect(TestBed.inject(CapturaServicio).hay()).toBe(false);
    expect(m.el.querySelectorAll('[data-pendiente]').length).toBe(0);
    expect(m.el.querySelector('[data-captura]')).toBeNull();
  });

  it('una captura sin guardar tampoco pasa a otra persona que inicia sesión sin cerrar la pantalla', async () => {
    const m = await montar();
    await capturar(m, 'COD-001', '4');
    const p = TestBed.inject(SesionServicio).iniciar('otra', 'secreta-123');
    m.ctl.expectOne(`${API}/core/sesiones`).flush({ ...respuestaDeInicio(2), usuarioId: 'u2' });
    await p;
    responderPermisos(m.ctl, permisos(...TODOS));
    await asentar(m.f);
    expect(TestBed.inject(CapturaServicio).hay()).toBe(false);
    expect(m.el.querySelectorAll('[data-pendiente]').length).toBe(0);
  });

  it('revisión 1: una cantidad con coma no se acepta, ni «1,5» ni «1,500», y se pide el punto decimal', async () => {
    const m = await montar();
    for (const mala of ['1,5', '1,500']) {
      await capturar(m, 'COD-001', mala);
      expect(m.el.textContent).toContain('punto decimal y sin separador de miles');
      expect(m.el.querySelectorAll('[data-pendiente]').length).toBe(0);
    }
    await capturar(m, 'COD-001', '1.5');
    const t = m.el.querySelector('[data-total-pendiente]') as HTMLInputElement;
    t.value = '2,5';
    t.dispatchEvent(new Event('change'));
    await asentar(m.f);
    expect(m.el.querySelector('[data-aviso-captura]')?.textContent).toContain('punto decimal');
    boton(m.el, 'Guardar captura')?.click();
    await asentar(m.f);
    expect(m.ctl.expectOne(`${INV}/conteos/ct-1/capturar`).request.body).toEqual({
      lineas: [{ conceptoId: 'c-1', cantidad: 1.5 }],
      version: 3,
    });
  });

  it('revisión 2: sumar 0.57 + 1 da 1.57, no 1.5699999999999998, también al enviar', async () => {
    const m = await montar({ ...base, lineas: [{ ...L1, cantidadContada: 0.57 }, L2] });
    await capturar(m, 'COD-001');
    expect(m.el.querySelector('[data-aviso-captura]')?.textContent).toContain(
      'total a guardar 1.57',
    );
    boton(m.el, 'Guardar captura')?.click();
    await asentar(m.f);
    const q = m.ctl.expectOne(`${INV}/conteos/ct-1/capturar`);
    expect((q.request.body as { lineas: { cantidad: number }[] }).lineas[0].cantidad).toBe(1.57);
  });

  it('revisión 3: A suma 2, B guarda, A recibe 409, se relee y A guarda el total nuevo; nunca el viejo', async () => {
    const m = await montar({ ...base, lineas: [{ ...L1, cantidadContada: 4 }, L2] });
    await capturar(m, 'COD-001');
    await capturar(m, 'COD-001');
    expect(m.el.querySelector('[data-intencion]')?.textContent).toContain('Sumar 2');
    boton(m.el, 'Guardar captura')?.click();
    await asentar(m.f);
    // A manda 4 + 2 = 6 con la versión que leyó…
    const primera = m.ctl.expectOne(`${INV}/conteos/ct-1/capturar`);
    expect(primera.request.body).toEqual({
      lineas: [{ conceptoId: 'c-1', cantidad: 6 }],
      version: 3,
    });
    // …pero B ya guardó 7 (versión 4).
    primera.flush({ codigo: 'core.version_obsoleta' }, { status: 409, statusText: 'x' });
    await asentar(m.f);
    m.ctl
      .expectOne(`${INV}/conteos/ct-1?pagina=1&tamano=5&q=COD-001`)
      .flush({ ...base, version: 4, lineas: [{ ...L1, cantidadContada: 7 }] });
    await asentar(m.f);
    m.ctl
      .expectOne(`${INV}/conteos/ct-1?pagina=1&tamano=100`)
      .flush({ ...base, version: 4, lineas: [{ ...L1, cantidadContada: 7 }, L2] });
    await asentar(m.f);
    m.ctl.expectNone(`${INV}/conteos/ct-1/capturar`); // no se reenvía solo
    expect(m.el.querySelector('[data-error-accion]')?.textContent).toContain(
      'Otra persona guardó cambios en este conteo',
    );
    expect((m.el.querySelector('[data-total-pendiente]') as HTMLInputElement).value).toBe('9');
    boton(m.el, 'Guardar captura')?.click();
    await asentar(m.f);
    const segunda = m.ctl.expectOne(`${INV}/conteos/ct-1/capturar`);
    expect(segunda.request.body).toEqual({
      lineas: [{ conceptoId: 'c-1', cantidad: 9 }],
      version: 4,
    });
    expect(JSON.stringify(segunda.request.body)).not.toContain('"cantidad":6');
  });

  it('revisión 3: lo escrito que la otra persona cambió pide confirmar, mostrando los dos números', async () => {
    const m = await montar({ ...base, lineas: [{ ...L1, cantidadContada: 4 }, L2] });
    await capturar(m, 'COD-001', '5');
    boton(m.el, 'Guardar captura')?.click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${INV}/conteos/ct-1/capturar`)
      .flush({ codigo: 'core.version_obsoleta' }, { status: 409, statusText: 'x' });
    await asentar(m.f);
    m.ctl
      .expectOne(`${INV}/conteos/ct-1?pagina=1&tamano=5&q=COD-001`)
      .flush({ ...base, version: 4, lineas: [{ ...L1, cantidadContada: 7 }] });
    await asentar(m.f);
    m.ctl
      .expectOne(`${INV}/conteos/ct-1?pagina=1&tamano=100`)
      .flush({ ...base, version: 4, lineas: [{ ...L1, cantidadContada: 7 }, L2] });
    await asentar(m.f);
    const c = m.el.querySelector('[data-conflicto]')?.textContent ?? '';
    expect(c).toContain('dejó 7');
    expect(c).toContain('reemplazarlo por 5');
    expect((m.el.querySelector('[data-guardar]') as HTMLButtonElement).disabled).toBe(true);
    boton(m.el, 'Reemplazar por 5')?.click();
    await asentar(m.f);
    boton(m.el, 'Guardar captura')?.click();
    await asentar(m.f);
    expect(m.ctl.expectOne(`${INV}/conteos/ct-1/capturar`).request.body).toEqual({
      lineas: [{ conceptoId: 'c-1', cantidad: 5 }],
      version: 4,
    });
  });

  it('revisión 3: al buscar o paginar lo pendiente se conserva y lo sumado se recalcula con la lectura nueva', async () => {
    const m = await montar({ ...base, lineas: [{ ...L1, cantidadContada: 4 }, L2] });
    await capturar(m, 'COD-001');
    escribir(m.el.querySelector('ui-busqueda input'), 'COD-001');
    await new Promise((r) => setTimeout(r, 400));
    await asentar(m.f);
    m.ctl
      .expectOne(`${INV}/conteos/ct-1?pagina=1&tamano=100&q=COD-001`)
      .flush({ ...base, version: 4, lineas: [{ ...L1, cantidadContada: 10 }] });
    await asentar(m.f);
    expect(m.el.querySelectorAll('[data-pendiente]').length).toBe(1);
    expect((m.el.querySelector('[data-total-pendiente]') as HTMLInputElement).value).toBe('11');
  });

  it('revisión 4: recargar o cerrar la pestaña con una captura a medias pide confirmación; sin captura no', async () => {
    const m = await montar();
    const sin = new Event('beforeunload', { cancelable: true });
    window.dispatchEvent(sin);
    expect(sin.defaultPrevented).toBe(false);
    await capturar(m, 'COD-001', '2');
    const con = new Event('beforeunload', { cancelable: true });
    window.dispatchEvent(con);
    expect(con.defaultPrevented).toBe(true);
  });

  it('quien contó no puede autorizar: el error se dice con su texto', async () => {
    const m = await montar(cerrado);
    await pedirAutorizar(m);
    boton(capa(), 'Autorizar diferencias')?.click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${INV}/conteos/ct-1/autorizar`)
      .flush({ codigo: 'inv.conteo.autorizacion_del_contador' }, { status: 422, statusText: 'x' });
    await asentar(m.f);
    expect(m.el.querySelector('[data-error-accion]')?.textContent).toContain(
      'Quien contó no puede autorizar',
    );
  });

  it('CP-INV-65: ajuste_posterior nombra cada línea ya ajustada con el folio del otro conteo', async () => {
    const m = await montar(cerrado);
    await pedirAutorizar(m);
    boton(capa(), 'Autorizar diferencias')?.click();
    await asentar(m.f);
    m.ctl.expectOne(`${INV}/conteos/ct-1/autorizar`).flush(
      {
        codigo: 'inv.conteo.ajuste_posterior',
        lineas: [{ lineaId: 'l-1', conceptoId: 'c-1', codigo: 'COD-001', folio: 'CT-0009' }],
      },
      { status: 422, statusText: 'x' },
    );
    await asentar(m.f);
    const lista = m.el.querySelector('[data-ajuste-posterior]');
    expect(lista?.querySelectorAll('li').length).toBe(1);
    expect(lista?.textContent).toContain('COD-001: ya lo ajustó el conteo CT-0009.');
    expect(m.el.querySelector('[data-error-accion]')?.textContent).toContain(
      'Desmarque esas líneas',
    );
  });

  it('cancelar: pide motivo y manda motivo y version', async () => {
    const m = await montar();
    (m.el.querySelector('[data-cancelar]') as HTMLButtonElement).click();
    await asentar(m.f);
    boton(capa(), 'Cancelar conteo')?.click();
    await asentar(m.f);
    m.ctl.expectNone(`${INV}/conteos/ct-1/cancelar`);
    escribir(campoPorEtiqueta(capa(), 'Motivo'), 'abandonado');
    await asentar(m.f);
    boton(capa(), 'Cancelar conteo')?.click();
    await asentar(m.f);
    expect(m.ctl.expectOne(`${INV}/conteos/ct-1/cancelar`).request.body).toEqual({
      motivo: 'abandonado',
      version: 3,
    });
  });

  it('permisos: quien solo autoriza no captura ni cierra; quien solo cuenta no autoriza', async () => {
    const a = await montar(cerrado, ['inv.ajuste.autorizar']);
    expect(a.el.querySelector('[data-captura]')).toBeNull();
    expect(a.el.querySelector('[data-cerrar]')).toBeNull();
    expect(a.el.querySelector('[data-autorizar]')).not.toBeNull();
    limpiar();
    TestBed.resetTestingModule();
    const c = await montar(cerrado, ['inv.conteo.ejecutar']);
    expect(c.el.querySelector('[data-autorizar]')).toBeNull();
    expect(c.el.querySelector('[data-autorizar-linea]')).toBeNull();
  });

  /** Una diferencia por línea; el conteo tiene 101 líneas, en dos páginas. */
  const con = (n: number) => ({
    ...L1,
    id: `l-${n}`,
    conceptoId: `c-${n}`,
    codigo: `COD-${n}`,
    nombre: `Concepto de prueba ${n}`,
    cantidadContada: 1,
    existenciaFoto: 2,
    movimientosDurante: 0,
    diferencia: -1,
  });
  const pagina1 = { ...cerrado, totalLineas: 101, lineas: [con(1), con(2)] };
  const pagina2 = { ...cerrado, totalLineas: 101, pagina: 2, lineas: [con(3)] };
  const URL2 = `${INV}/conteos/ct-1?pagina=2&tamano=100`;

  async function autorizarDosPaginas(m: Awaited<ReturnType<typeof montar>>) {
    await pedirAutorizar(m, pagina1);
    m.ctl.expectOne(URL2).flush(pagina2);
    await asentar(m.f);
  }

  async function confirmarYLeerCuerpo(m: Awaited<ReturnType<typeof montar>>) {
    boton(capa(), 'Autorizar diferencias')?.click();
    await asentar(m.f);
    return m.ctl.expectOne(`${INV}/conteos/ct-1/autorizar`).request.body;
  }

  const casillas = (m: Awaited<ReturnType<typeof montar>>) =>
    Array.from(m.el.querySelectorAll<HTMLInputElement>('[data-autorizar-linea]'));

  it('A1 (BR-CORE-004): lo desmarcado en una página se conserva y viajan las diferencias de todas', async () => {
    const m = await montar(pagina1);
    casillas(m)[1].click();
    await asentar(m.f);
    (m.f.componentInstance as unknown as { irA(p: number): void }).irA(2);
    await asentar(m.f);
    m.ctl.expectOne(URL2).flush(pagina2);
    await asentar(m.f);
    await autorizarDosPaginas(m);
    expect(capa().textContent).toContain('se autorizan 2 de 3 diferencias');
    expect(await confirmarYLeerCuerpo(m)).toEqual({ lineaIds: ['l-1', 'l-3'], version: 4 });
  });

  it('A1: con una búsqueda puesta lee el conteo completo sin q, no descarta lo no visto y dice cuántas son', async () => {
    const m = await montar(pagina1);
    casillas(m)[0].click();
    escribir(m.el.querySelector('ui-busqueda input'), 'COD-2');
    await new Promise((r) => setTimeout(r, 400));
    await asentar(m.f);
    m.ctl
      .expectOne(`${INV}/conteos/ct-1?pagina=1&tamano=100&q=COD-2`)
      .flush({ ...cerrado, totalLineas: 1, lineas: [con(2)] });
    await asentar(m.f);
    await autorizarDosPaginas(m);
    expect(await confirmarYLeerCuerpo(m)).toEqual({ lineaIds: ['l-2', 'l-3'], version: 4 });
  });

  it('A1: sin nada desmarcado se omite lineaIds y la confirmación cuenta las diferencias de todas las páginas', async () => {
    const m = await montar(pagina1);
    await autorizarDosPaginas(m);
    expect(capa().textContent).toContain('se autorizan 3 de 3 diferencias');
    expect(await confirmarYLeerCuerpo(m)).toEqual({ version: 4 });
  });

  it('A1: aunque lo visible quede desmarcado, se pueden autorizar las diferencias de otra página', async () => {
    const m = await montar(pagina1);
    for (const c of casillas(m)) c.click();
    await asentar(m.f);
    await autorizarDosPaginas(m);
    expect(await confirmarYLeerCuerpo(m)).toEqual({ lineaIds: ['l-3'], version: 4 });
  });

  it('A1: si una página no se puede leer no se autoriza nada', async () => {
    const m = await montar(pagina1);
    await pedirAutorizar(m, pagina1);
    m.ctl.expectOne(URL2).flush({}, { status: 500, statusText: 'x' });
    await asentar(m.f);
    expect(m.el.querySelector('[data-error-accion]')).not.toBeNull();
    expect(capa()).toBeNull();
    m.ctl.expectNone(`${INV}/conteos/ct-1/autorizar`);
  });

  it('A1: si el conteo cambió de versión mientras se leía, se relee y no se pregunta', async () => {
    const m = await montar(pagina1);
    await pedirAutorizar(m, pagina1);
    m.ctl.expectOne(URL2).flush({ ...pagina2, version: 5 });
    await asentar(m.f);
    expect(m.el.querySelector('[data-error-accion]')?.textContent).toContain('cambió');
    m.ctl.expectOne(URL).flush({ ...pagina1, version: 5 });
    await asentar(m.f);
    m.ctl.expectNone(`${INV}/conteos/ct-1/autorizar`);
  });

  /** Dos lecturas seguidas de productos que no están en la página: la búsqueda tarda. */
  async function dosLecturas(segundo = 'EAN-2') {
    const m = await montar();
    for (const codigo of ['EAN-1', segundo]) {
      escribir(campoPorEtiqueta(m.el, 'Código de barras'), codigo);
      boton(m.el, 'Agregar a la captura')?.click();
      await asentar(m.f);
    }
    return m;
  }
  const buscado = (codigo: string) => `${INV}/conteos/ct-1?pagina=1&tamano=5&q=${codigo}`;
  const hallazgo = { ...base, lineas: [{ ...L1, conceptoId: 'c-9', codigo: 'COD-009' }] };

  it('A2 (L29): la segunda lectura no se pierde mientras se busca la primera; cuentan dos piezas', async () => {
    const m = await dosLecturas('EAN-1');
    expect(campoPorEtiqueta(m.el, 'Código de barras')?.value).toBe('');
    expect((m.el.querySelector('[data-cerrar]') as HTMLButtonElement).disabled).toBe(true);
    m.ctl.expectOne(buscado('EAN-1')).flush(hallazgo);
    await asentar(m.f);
    m.ctl.expectOne(buscado('EAN-1')).flush(hallazgo);
    await asentar(m.f);
    expect(m.el.querySelector('[data-intencion]')?.textContent).toContain('Sumar 2');
  });

  it('A2: una lectura que falla se dice con su código, no detiene la siguiente y se puede reintentar', async () => {
    const m = await dosLecturas();
    m.ctl.expectOne(buscado('EAN-1')).error(new ProgressEvent('error'));
    await asentar(m.f);
    m.ctl.expectOne(buscado('EAN-2')).flush(hallazgo);
    await asentar(m.f);
    const fallo = m.el.querySelector('[data-no-agregada]');
    expect(fallo?.textContent).toContain('EAN-1');
    expect(m.el.querySelectorAll('[data-pendiente]').length).toBe(1);
    expect(TestBed.inject(CapturaServicio).hay()).toBe(true);
    boton(m.el, 'Reintentar')?.click();
    await asentar(m.f);
    m.ctl.expectOne(buscado('EAN-1')).flush(hallazgo);
    await asentar(m.f);
    expect(m.el.querySelector('[data-no-agregada]')).toBeNull();
    expect(m.el.querySelector('[data-intencion]')?.textContent).toContain('Sumar 2');
  });

  it('IT-324: un fallo inesperado al agregar una lectura no deja el contador en marcha ni detiene la cola', async () => {
    const m = await montar();
    const inst = m.f.componentInstance as unknown as {
      agregarLectura(p: unknown, r: unknown): void;
    };
    vi.spyOn(inst, 'agregarLectura').mockImplementationOnce(() => {
      throw new Error('fallo inesperado');
    });
    escribir(campoPorEtiqueta(m.el, 'Código de barras'), 'EAN-1');
    boton(m.el, 'Agregar a la captura')?.click();
    await asentar(m.f);
    m.ctl.expectOne(buscado('EAN-1')).flush(hallazgo);
    await asentar(m.f);
    expect(m.el.querySelector('[data-leyendo]')).toBeNull();
    expect(m.el.querySelector('[data-no-agregada]')?.textContent).toContain('EAN-1');
    escribir(campoPorEtiqueta(m.el, 'Código de barras'), 'EAN-2');
    boton(m.el, 'Agregar a la captura')?.click();
    await asentar(m.f);
    m.ctl.expectOne(buscado('EAN-2')).flush(hallazgo);
    await asentar(m.f);
    expect(m.el.querySelectorAll('[data-pendiente]').length).toBe(1);
  });

  it('A3: la respuesta atrasada de una búsqueda anterior no pisa la actual', async () => {
    const m = await montar();
    const buscar = async (q: string) => {
      escribir(m.el.querySelector('ui-busqueda input'), q);
      await new Promise((r) => setTimeout(r, 400));
      await asentar(m.f);
      return m.ctl.expectOne(`${INV}/conteos/ct-1?pagina=1&tamano=100&q=${q}`);
    };
    const vieja = await buscar('uno');
    const nueva = await buscar('dos');
    nueva.flush({ ...base, lineas: [L2] });
    await asentar(m.f);
    vieja.flush({ ...base, lineas: [L1] });
    await asentar(m.f);
    const t = m.el.querySelector('[data-lineas]')?.textContent ?? '';
    expect(t).toContain('COD-002');
    expect(t).not.toContain('COD-001');
  });

  it('un error al cargar se dice como error', async () => {
    const ctl = configurarConRuta('ct-1');
    await conSesion(ctl, permisos(...TODOS));
    const f = TestBed.createComponent(ConteoDetalle);
    f.detectChanges();
    responderAlmacenes(ctl);
    ctl.expectOne(URL).flush({}, { status: 500, statusText: 'x' });
    await asentar(f);
    expect((f.nativeElement as HTMLElement).querySelector('[data-error]')).not.toBeNull();
  });

  it('axe, abierto y cerrado', async () => {
    const m = await montar();
    expect(await violacionesAxe(m.el)).toEqual([]);
    limpiar();
    TestBed.resetTestingModule();
    const n = await montar(cerrado);
    expect(await violacionesAxe(n.el)).toEqual([]);
  });
});
