import { TestBed } from '@angular/core/testing';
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
} from '../../pruebas/aplicacion';
import { INV, responderAlmacenes } from '../../pruebas/inv';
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
      movimientosDurante: 0,
      diferencia: 0,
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

async function montar(conteo: object = base, p = TODOS) {
  const ctl = configurarConRuta('ct-1');
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(ConteoDetalle);
  f.detectChanges();
  responderAlmacenes(ctl);
  ctl.expectOne(URL).flush(conteo);
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

async function capturar(m: Awaited<ReturnType<typeof montar>>, codigo: string, cantidad: string) {
  escribir(campoPorEtiqueta(m.el, 'Código de barras'), codigo);
  boton(m.el, 'Buscar código')?.click();
  await asentar(m.f);
  escribir(campoPorEtiqueta(m.el, 'Cantidad contada'), cantidad);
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

  it('un cero contado de verdad se escribe y se envía como 0; una cantidad vacía no se acepta', async () => {
    const m = await montar();
    escribir(campoPorEtiqueta(m.el, 'Código de barras'), 'COD-002');
    boton(m.el, 'Buscar código')?.click();
    await asentar(m.f);
    boton(m.el, 'Agregar a la captura')?.click();
    await asentar(m.f);
    expect(m.el.textContent).toContain('Escribe la cantidad contada');
    escribir(campoPorEtiqueta(m.el, 'Cantidad contada'), '0');
    boton(m.el, 'Agregar a la captura')?.click();
    await asentar(m.f);
    boton(m.el, 'Guardar captura')?.click();
    await asentar(m.f);
    expect(m.ctl.expectOne(`${INV}/conteos/ct-1/capturar`).request.body).toEqual({
      lineas: [{ conceptoId: 'c-2', cantidad: 0 }],
      version: 3,
    });
  });

  it('criterio 8 (mutación): reenviar la misma captura tras un corte usa la misma Idempotency-Key; otra captura, otra', async () => {
    const m = await montar();
    await capturar(m, 'COD-001', '4');
    boton(m.el, 'Guardar captura')?.click();
    await asentar(m.f);
    const q1 = m.ctl.expectOne(`${INV}/conteos/ct-1/capturar`);
    const k1 = q1.request.headers.get('Idempotency-Key');
    q1.error(new ProgressEvent('error'));
    await asentar(m.f);
    boton(m.el, 'Guardar captura')?.click();
    await asentar(m.f);
    const q2 = m.ctl.expectOne(`${INV}/conteos/ct-1/capturar`);
    expect(q2.request.headers.get('Idempotency-Key')).toBe(k1);
    q2.error(new ProgressEvent('error'));
    await asentar(m.f);
    // Otra captura (cuerpo distinto): clave nueva, para no chocar con cuerpo_distinto.
    await capturar(m, 'COD-002', '1');
    boton(m.el, 'Guardar captura')?.click();
    await asentar(m.f);
    const q3 = m.ctl.expectOne(`${INV}/conteos/ct-1/capturar`);
    expect(q3.request.headers.get('Idempotency-Key')).not.toBe(k1);
  });

  it('capturar el mismo producto dos veces reemplaza la captura anterior y lo dice', async () => {
    const m = await montar();
    await capturar(m, 'COD-001', '4');
    await capturar(m, 'COD-001', '6');
    expect(m.el.querySelectorAll('[data-pendiente]').length).toBe(1);
    expect(m.el.querySelector('[data-aviso-captura]')?.textContent).toContain('Se reemplazó');
    boton(m.el, 'Guardar captura')?.click();
    await asentar(m.f);
    expect(m.ctl.expectOne(`${INV}/conteos/ct-1/capturar`).request.body).toEqual({
      lineas: [{ conceptoId: 'c-1', cantidad: 6 }],
      version: 3,
    });
  });

  it('un código que no está en el conteo se busca en el catálogo con permiso; sin permiso se dice', async () => {
    const m = await montar(base, [...TODOS, 'cat.producto.consultar']);
    escribir(campoPorEtiqueta(m.el, 'Código de barras'), 'ZZ-9');
    boton(m.el, 'Buscar código')?.click();
    await asentar(m.f);
    m.ctl
      .expectOne(`${API}/cat/conceptos?pagina=1&tamano=5&codigo=ZZ-9`)
      .flush(pagina([{ id: 'c-9', codigo: 'ZZ-9', nombre: 'Hallazgo de prueba', codigos: [] }], 5));
    await asentar(m.f);
    expect(m.el.querySelector('[data-seleccion]')?.textContent).toContain('Hallazgo de prueba');
    limpiar();
    TestBed.resetTestingModule();
    const s = await montar();
    escribir(campoPorEtiqueta(s.el, 'Código de barras'), 'ZZ-9');
    boton(s.el, 'Buscar código')?.click();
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
    (m.el.querySelector('[data-autorizar]') as HTMLButtonElement).click();
    await asentar(m.f);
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
    (n.el.querySelector('[data-autorizar]') as HTMLButtonElement).click();
    await asentar(n.f);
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

  it('quien contó no puede autorizar: el error se dice con su texto', async () => {
    const m = await montar(cerrado);
    (m.el.querySelector('[data-autorizar]') as HTMLButtonElement).click();
    await asentar(m.f);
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
