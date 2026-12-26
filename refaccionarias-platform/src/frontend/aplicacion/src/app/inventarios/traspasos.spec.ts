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
  configurar,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { CONCEPTO_A, INV, elegirOpcion, responderAlmacenes } from '../../pruebas/inv';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { Traspasos } from './traspasos';

const URL = `${INV}/traspasos?pagina=1&tamano=50&destino=almacen`;
const L1 = {
  id: 'tl-1',
  conceptoId: 'c-1',
  codigo: 'COD-001',
  nombre: 'Concepto de prueba uno',
  cantidadSolicitada: 5,
  cantidadEnviada: 0,
  cantidadRecibida: 0,
  cantidadDanada: 0,
  diferencia: 0,
};
const L2 = {
  ...L1,
  id: 'tl-2',
  conceptoId: 'c-2',
  codigo: 'COD-002',
  nombre: 'Concepto de prueba dos',
  cantidadSolicitada: 3,
};
const TRASPASO = {
  id: 'tp-1',
  folio: 'TP-0001',
  almacenOrigenId: 'al-1',
  almacenDestinoId: 'al-2',
  estado: 'solicitado',
  motivo: 'Motivo de prueba',
  solicitadoPor: { id: 'u-1', nombre: 'Usuaria de prueba' },
  autorizadoPor: null,
  enviadoPor: null,
  enviadoEn: null,
  cerradoEn: null,
  ajusteId: null,
  lineas: [L1, L2],
  version: 2,
};
const enviado = {
  ...TRASPASO,
  estado: 'enviado',
  version: 4,
  enviadoEn: '2026-12-01T10:00:00-06:00',
  lineas: [
    { ...L1, cantidadEnviada: 5 },
    { ...L2, cantidadEnviada: 3 },
  ],
};
const dialogo = () => document.querySelector('[role="alertdialog"]') as HTMLElement;
const panel = () => document.querySelector('.ui-panel-lateral') as HTMLElement;
const TODOS = [
  'inv.traspaso.solicitar',
  'inv.traspaso.autorizar',
  'inv.traspaso.recibir',
  'inv.existencia.consultar',
  'cat.producto.consultar',
];

async function montar(p = TODOS, filas: object[] = [TRASPASO]) {
  const ctl = configurar();
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(Traspasos);
  f.detectChanges();
  responderAlmacenes(ctl);
  if (p.some((x) => x.startsWith('inv.traspaso'))) ctl.expectOne(URL).flush(pagina(filas));
  await asentar(f);
  const esperar = () => asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement, esperar };
}

async function abrirDetalle(m: Awaited<ReturnType<typeof montar>>, t: object = TRASPASO) {
  boton(m.el, 'Ver traspaso TP-0001')?.click();
  await m.esperar();
  m.ctl.expectOne(`${INV}/traspasos/tp-1`).flush(t);
  await m.esperar();
}

describe('Traspasos (IT-030; SPEC-INV-002 §5.1, FR-INV-013, BR-INV-007)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('lista folio, origen → destino y estado', async () => {
    const m = await montar();
    const t = m.el.textContent ?? '';
    expect(t).toContain('TP-0001');
    expect(t).toContain('AL1 · Almacén de prueba uno → AL2 · Almacén de prueba dos');
    expect(t).toContain('Solicitado');
  });

  it('solicitar: valida origen, destino y productos; no se envía incompleto', async () => {
    const m = await montar();
    boton(m.el, 'Solicitar traspaso')?.click();
    await m.esperar();
    (panel().querySelector('button[type="submit"]') as HTMLButtonElement).click();
    await m.esperar();
    const t = panel().textContent ?? '';
    expect(t).toContain('Elige el almacén de origen');
    expect(t).toContain('Elige el almacén de destino');
    expect(t).toContain('Agrega al menos un producto');
    m.ctl.expectNone(`${INV}/traspasos`);
  });

  it('solicitar: cuerpo exacto con Idempotency-Key; el destino no ofrece el origen', async () => {
    const m = await montar();
    boton(m.el, 'Solicitar traspaso')?.click();
    await m.esperar();
    await elegirOpcion(m.esperar, panel(), 'Almacén de origen', 'AL1');
    (
      panel().querySelectorAll('ui-selector')[1].querySelector('[role="combobox"]') as HTMLElement
    ).click();
    await m.esperar();
    const opciones = Array.from(capa().querySelectorAll('[role="option"]')).map((o) =>
      o.textContent?.trim(),
    );
    expect(opciones.some((o) => o?.startsWith('AL1'))).toBe(false);
    (capa().querySelector('[role="option"]') as HTMLElement).click();
    await m.esperar();
    escribir(panel().querySelector('app-selector-concepto ui-busqueda input'), 'COD');
    await new Promise((r) => setTimeout(r, 400));
    await m.esperar();
    m.ctl
      .expectOne(`${API}/cat/conceptos?pagina=1&tamano=20&q=COD`)
      .flush(pagina([CONCEPTO_A], 20));
    await m.esperar();
    await elegirOpcion(
      m.esperar,
      panel().querySelector('app-selector-concepto') as HTMLElement,
      'Producto',
      'COD-001',
    );
    escribir(campoPorEtiqueta(panel(), 'Cantidad'), '5');
    boton(panel(), 'Agregar producto')?.click();
    await m.esperar();
    m.ctl.expectOne(`${API}/cat/conceptos/c-1`).flush(CONCEPTO_A);
    await m.esperar();
    (panel().querySelector('button[type="submit"]') as HTMLButtonElement).click();
    await m.esperar();
    const q = m.ctl.expectOne(`${INV}/traspasos`);
    expect(q.request.body).toEqual({
      traspasoId: expect.stringMatching(/^[0-9a-f]{8}-[0-9a-f]{4}-7/),
      almacenOrigenId: 'al-1',
      almacenDestinoId: 'al-2',
      lineas: [{ conceptoId: 'c-1', cantidad: 5 }],
    });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
  });

  it('con un solo almacén activo dice que no hay a dónde traspasar', async () => {
    const ctl = configurar();
    await conSesion(ctl, permisos(...TODOS));
    const f = TestBed.createComponent(Traspasos);
    f.detectChanges();
    responderAlmacenes(ctl, [
      { id: 'al-1', clave: 'AL1', nombre: 'Único', tipo: 'vendible', activo: true, version: 1 },
    ]);
    ctl.expectOne(URL).flush(pagina([]));
    await asentar(f);
    boton(f.nativeElement, 'Solicitar traspaso')?.click();
    await asentar(f);
    expect(panel().querySelector('[data-pocos-almacenes]')).not.toBeNull();
  });

  it('autorizar no mueve nada: manda solo la version; rechazar pide motivo', async () => {
    const m = await montar();
    await abrirDetalle(m);
    (panel().querySelector('[data-autorizar]') as HTMLButtonElement).click();
    await m.esperar();
    const q = m.ctl.expectOne(`${INV}/traspasos/tp-1/autorizar`);
    expect(q.request.body).toEqual({ version: 2 });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush({ ...TRASPASO, estado: 'autorizado', version: 3 });
    await m.esperar();
    expect(panel().textContent).toContain('Autorizado');
  });

  it('rechazar: motivo obligatorio y cuerpo exacto', async () => {
    const m = await montar();
    await abrirDetalle(m);
    (panel().querySelector('[data-rechazar]') as HTMLButtonElement).click();
    await m.esperar();
    escribir(campoPorEtiqueta(capa(), 'Motivo'), 'no hay necesidad');
    await m.esperar();
    boton(capa(), 'Rechazar traspaso')?.click();
    await m.esperar();
    expect(m.ctl.expectOne(`${INV}/traspasos/tp-1/rechazar`).request.body).toEqual({
      motivo: 'no hay necesidad',
      version: 2,
    });
  });

  it('enviar lo solicitado no manda líneas; enviar menos manda solo esas; más de lo solicitado no se envía', async () => {
    const aut = { ...TRASPASO, estado: 'autorizado', version: 3 };
    const m = await montar();
    await abrirDetalle(m, aut);
    (panel().querySelector('[data-enviar]') as HTMLButtonElement).click();
    await m.esperar();
    (panel().querySelector('[data-confirmar-envio]') as HTMLButtonElement).click();
    await m.esperar();
    const q = m.ctl.expectOne(`${INV}/traspasos/tp-1/enviar`);
    expect(q.request.body).toEqual({ version: 3 });
    q.flush(
      { codigo: 'inv.traspaso.cantidad_mayor_disponible', detalle: { disponible: 1 } },
      { status: 422, statusText: 'x' },
    );
    await m.esperar();
    expect(panel().querySelector('[data-error]')?.textContent).toContain('mayor que el disponible');

    const campos = panel().querySelectorAll('[data-enviar-linea]');
    escribir(campos[0], '2');
    escribir(campos[1], '9');
    (panel().querySelector('[data-confirmar-envio]') as HTMLButtonElement).click();
    await m.esperar();
    m.ctl.expectNone(`${INV}/traspasos/tp-1/enviar`);
    expect(panel().querySelector('[data-error-modo]')?.textContent).toContain(
      'mayor que la solicitada',
    );
    escribir(campos[1], '0');
    (panel().querySelector('[data-confirmar-envio]') as HTMLButtonElement).click();
    await m.esperar();
    expect(m.ctl.expectOne(`${INV}/traspasos/tp-1/enviar`).request.body).toEqual({
      lineas: [{ lineaId: 'tl-1', cantidad: 2 }],
      version: 3,
    });
  });

  it('recibir con lector: cada código suma una pieza; solo viajan las líneas tocadas, de forma incremental', async () => {
    const m = await montar();
    await abrirDetalle(m, enviado);
    (panel().querySelector('[data-recibir]') as HTMLButtonElement).click();
    await m.esperar();
    for (let i = 0; i < 2; i++) {
      escribir(campoPorEtiqueta(panel(), 'Código de barras'), 'cod-001');
      (panel().querySelector('[data-lectura]') as HTMLFormElement).dispatchEvent(
        new Event('submit'),
      );
      await m.esperar();
    }
    expect(panel().querySelector('[data-aviso-lectura]')?.textContent).toContain('2 recibidas');
    escribir(panel().querySelectorAll('[data-danada-linea]')[0], '1');
    (panel().querySelector('[data-confirmar-recepcion]') as HTMLButtonElement).click();
    await m.esperar();
    const q = m.ctl.expectOne(`${INV}/traspasos/tp-1/recibir`);
    expect(q.request.body).toEqual({
      lineas: [{ lineaId: 'tl-1', cantidadRecibida: 2, cantidadDanada: 1 }],
      version: 4,
    });
    expect(JSON.stringify(q.request.body)).not.toContain('tl-2');
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
  });

  it('recibir: un código ajeno se dice; más de lo que falta no se envía; sin nada capturado tampoco', async () => {
    const m = await montar();
    await abrirDetalle(m, enviado);
    (panel().querySelector('[data-recibir]') as HTMLButtonElement).click();
    await m.esperar();
    (panel().querySelector('[data-confirmar-recepcion]') as HTMLButtonElement).click();
    await m.esperar();
    expect(panel().querySelector('[data-error-modo]')?.textContent).toContain('al menos una pieza');
    escribir(campoPorEtiqueta(panel(), 'Código de barras'), 'ZZZ');
    (panel().querySelector('[data-lectura]') as HTMLFormElement).dispatchEvent(new Event('submit'));
    await m.esperar();
    m.ctl.expectOne(`${API}/cat/conceptos?pagina=1&tamano=5&codigo=ZZZ`).flush(pagina([], 5));
    await m.esperar();
    expect(panel().textContent).toContain('Ese código no está en este traspaso');
    escribir(panel().querySelectorAll('[data-recibida-linea]')[0], '4');
    escribir(panel().querySelectorAll('[data-danada-linea]')[0], '2');
    (panel().querySelector('[data-confirmar-recepcion]') as HTMLButtonElement).click();
    await m.esperar();
    expect(panel().querySelector('[data-error-modo]')?.textContent).toContain('no puede exceder');
    m.ctl.expectNone(`${INV}/traspasos/tp-1/recibir`);
  });

  it('cerrar con diferencia exige motivo y avisa del ajuste; sin diferencia cierra sin motivo', async () => {
    const parcial = {
      ...enviado,
      estado: 'recibidoParcial',
      version: 6,
      lineas: [
        { ...L1, cantidadEnviada: 5, cantidadRecibida: 3, cantidadDanada: 1, diferencia: 1 },
        { ...L2, cantidadEnviada: 3, cantidadRecibida: 3, diferencia: 0 },
      ],
    };
    const m = await montar();
    await abrirDetalle(m, parcial);
    (panel().querySelector('[data-cerrar]') as HTMLButtonElement).click();
    await m.esperar();
    expect(boton(dialogo(), 'Cerrar traspaso')?.disabled).toBe(true);
    escribir(campoPorEtiqueta(capa(), 'Motivo'), 'faltó una pieza');
    await m.esperar();
    boton(dialogo(), 'Cerrar traspaso')?.click();
    await m.esperar();
    const q = m.ctl.expectOne(`${INV}/traspasos/tp-1/cerrar`);
    expect(q.request.body).toEqual({ motivo: 'faltó una pieza', version: 6 });
    q.flush({ ...parcial, estado: 'cerrado', ajusteId: 'aj-9', version: 7 });
    await m.esperar();
    expect(panel().querySelector('[data-ajuste]')?.textContent).toContain('ajuste por autorizar');

    limpiar();
    TestBed.resetTestingModule();
    const n = await montar();
    await abrirDetalle(n, {
      ...enviado,
      estado: 'recibido',
      version: 8,
      lineas: [{ ...L1, cantidadEnviada: 5, cantidadRecibida: 5 }],
    });
    (panel().querySelector('[data-cerrar]') as HTMLButtonElement).click();
    await n.esperar();
    boton(dialogo(), 'Cerrar traspaso')?.click();
    await n.esperar();
    expect(n.ctl.expectOne(`${INV}/traspasos/tp-1/cerrar`).request.body).toEqual({ version: 8 });
  });

  it('una acción fuera de estado se dice con su texto', async () => {
    const m = await montar();
    await abrirDetalle(m);
    (panel().querySelector('[data-autorizar]') as HTMLButtonElement).click();
    await m.esperar();
    m.ctl
      .expectOne(`${INV}/traspasos/tp-1/autorizar`)
      .flush({ codigo: 'inv.traspaso.transicion_invalida' }, { status: 409, statusText: 'x' });
    await m.esperar();
    expect(panel().querySelector('[data-error]')?.textContent).toContain(
      'no es válida en el estado actual',
    );
  });

  it('quien solo recibe no autoriza ni solicita; quien solo solicita no recibe; sin permisos no se pide nada', async () => {
    const a = await montar(['inv.traspaso.recibir'], [TRASPASO]);
    expect(a.el.querySelector('[data-nuevo]')).toBeNull();
    await abrirDetalle(a);
    expect(panel().querySelector('[data-autorizar]')).toBeNull();
    limpiar();
    TestBed.resetTestingModule();
    const b = await montar(['inv.traspaso.solicitar'], [TRASPASO]);
    await abrirDetalle(b, enviado);
    expect(panel().querySelector('[data-recibir]')).toBeNull();
    limpiar();
    TestBed.resetTestingModule();
    const c = await montar(['inv.existencia.consultar']);
    expect(c.el.textContent).toContain('No tienes permiso');
    c.ctl.expectNone((r) => r.url.startsWith(`${INV}/traspasos`));
  });

  it('DEC-129 punto 7: enviar pide solicitar, rechazar pide autorizar, cerrar pide recibir', async () => {
    const aut = { ...TRASPASO, estado: 'autorizado', version: 3 };
    const recibido = {
      ...enviado,
      estado: 'recibido',
      version: 8,
      lineas: [{ ...L1, cantidadEnviada: 5, cantidadRecibida: 5 }],
    };
    const casos: [string, object, string, boolean][] = [
      ['inv.traspaso.solicitar', aut, '[data-enviar]', true],
      ['inv.traspaso.autorizar', aut, '[data-enviar]', false],
      ['inv.traspaso.recibir', aut, '[data-enviar]', false],
      ['inv.traspaso.recibir', recibido, '[data-cerrar]', true],
      ['inv.traspaso.solicitar', recibido, '[data-cerrar]', false],
      ['inv.traspaso.autorizar', recibido, '[data-cerrar]', false],
      ['inv.traspaso.autorizar', TRASPASO, '[data-rechazar]', true],
      ['inv.traspaso.solicitar', TRASPASO, '[data-rechazar]', false],
    ];
    for (const [i, [permiso, t, selector, visible]] of casos.entries()) {
      const m = await montar([permiso], [TRASPASO]);
      await abrirDetalle(m, t);
      expect(panel().querySelector(selector) !== null, `${permiso} ${selector}`).toBe(visible);
      // El último caso lo limpia afterEach.
      if (i < casos.length - 1) {
        limpiar();
        TestBed.resetTestingModule();
      }
    }
  });

  it('IT-030: una recepción a medias se registra y se borra al salir la sesión', async () => {
    const m = await montar();
    await abrirDetalle(m, enviado);
    expect(TestBed.inject(CapturaServicio).hay()).toBe(false);
    (panel().querySelector('[data-recibir]') as HTMLButtonElement).click();
    await m.esperar();
    escribir(panel().querySelectorAll('[data-recibida-linea]')[0], '2');
    expect(TestBed.inject(CapturaServicio).hay()).toBe(true);
    TestBed.inject(SesionServicio).cerrarLocal('usuario');
    await m.esperar();
    expect(TestBed.inject(CapturaServicio).hay()).toBe(false);
    expect(panel()?.querySelector('[data-recibida-linea]') ?? null).toBeNull();
  });

  it('revisión 1: una cantidad con coma no se acepta al solicitar, enviar ni recibir', async () => {
    const m = await montar();
    boton(m.el, 'Solicitar traspaso')?.click();
    await m.esperar();
    escribir(campoPorEtiqueta(panel(), 'Cantidad'), '1,5');
    boton(panel(), 'Agregar producto')?.click();
    await m.esperar();
    expect(panel().textContent).toContain('punto decimal y sin separador de miles');
    limpiar();
    TestBed.resetTestingModule();
    const aut = { ...TRASPASO, estado: 'autorizado', version: 3 };
    const e = await montar();
    await abrirDetalle(e, aut);
    (panel().querySelector('[data-enviar]') as HTMLButtonElement).click();
    await e.esperar();
    escribir(panel().querySelectorAll('[data-enviar-linea]')[0], '1,500');
    (panel().querySelector('[data-confirmar-envio]') as HTMLButtonElement).click();
    await e.esperar();
    expect(panel().querySelector('[data-error-modo]')?.textContent).toContain('punto decimal');
    e.ctl.expectNone(`${INV}/traspasos/tp-1/enviar`);
    limpiar();
    TestBed.resetTestingModule();
    const r = await montar();
    await abrirDetalle(r, enviado);
    (panel().querySelector('[data-recibir]') as HTMLButtonElement).click();
    await r.esperar();
    escribir(panel().querySelectorAll('[data-recibida-linea]')[0], '1,5');
    (panel().querySelector('[data-confirmar-recepcion]') as HTMLButtonElement).click();
    await r.esperar();
    expect(panel().querySelector('[data-error-modo]')?.textContent).toContain('punto decimal');
    r.ctl.expectNone(`${INV}/traspasos/tp-1/recibir`);
  });

  it('revisión 2: lo recibido más lo dañado se compara en decimales (0.1 + 0.2 cabe en 0.3)', async () => {
    const m = await montar();
    await abrirDetalle(m, {
      ...enviado,
      lineas: [
        { ...L1, cantidadEnviada: 0.3 },
        { ...L2, cantidadEnviada: 3 },
      ],
    });
    (panel().querySelector('[data-recibir]') as HTMLButtonElement).click();
    await m.esperar();
    escribir(panel().querySelectorAll('[data-recibida-linea]')[0], '0.1');
    escribir(panel().querySelectorAll('[data-danada-linea]')[0], '0.2');
    (panel().querySelector('[data-confirmar-recepcion]') as HTMLButtonElement).click();
    await m.esperar();
    expect(m.ctl.expectOne(`${INV}/traspasos/tp-1/recibir`).request.body).toEqual({
      lineas: [{ lineaId: 'tl-1', cantidadRecibida: 0.1, cantidadDanada: 0.2 }],
      version: 4,
    });
  });

  it('revisión 3: un 409 al recibir relee el traspaso, conserva lo capturado y no reenvía solo', async () => {
    const m = await montar();
    await abrirDetalle(m, enviado);
    (panel().querySelector('[data-recibir]') as HTMLButtonElement).click();
    await m.esperar();
    escribir(panel().querySelectorAll('[data-recibida-linea]')[0], '2');
    (panel().querySelector('[data-confirmar-recepcion]') as HTMLButtonElement).click();
    await m.esperar();
    m.ctl
      .expectOne(`${INV}/traspasos/tp-1/recibir`)
      .flush({ codigo: 'core.version_obsoleta' }, { status: 409, statusText: 'x' });
    await m.esperar();
    m.ctl.expectOne(`${INV}/traspasos/tp-1`).flush({ ...enviado, version: 5 });
    await m.esperar();
    expect(panel().querySelector('[data-error]')?.textContent).toContain(
      'Otra persona cambió este traspaso',
    );
    expect((panel().querySelectorAll('[data-recibida-linea]')[0] as HTMLInputElement).value).toBe(
      '2',
    );
    m.ctl.expectNone(`${INV}/traspasos/tp-1/recibir`);
    (panel().querySelector('[data-confirmar-recepcion]') as HTMLButtonElement).click();
    await m.esperar();
    expect(m.ctl.expectOne(`${INV}/traspasos/tp-1/recibir`).request.body).toEqual({
      lineas: [{ lineaId: 'tl-1', cantidadRecibida: 2 }],
      version: 5,
    });
  });

  it('respuesta perdida al recibir: queda por confirmar, no deja otra acción y el reintento es el mismo envío', async () => {
    const m = await montar();
    await abrirDetalle(m, enviado);
    (panel().querySelector('[data-recibir]') as HTMLButtonElement).click();
    await m.esperar();
    escribir(panel().querySelectorAll('[data-recibida-linea]')[0], '2');
    (panel().querySelector('[data-confirmar-recepcion]') as HTMLButtonElement).click();
    await m.esperar();
    const q1 = m.ctl.expectOne(`${INV}/traspasos/tp-1/recibir`);
    const clave = q1.request.headers.get('Idempotency-Key');
    q1.error(new ProgressEvent('error'));
    await m.esperar();
    expect(panel().querySelector('[data-por-confirmar]')?.textContent).toContain(
      'No sabemos si se guardó',
    );
    expect(
      (panel().querySelector('[data-confirmar-recepcion]') as HTMLButtonElement).disabled,
    ).toBe(true);
    // Cambiar lo capturado no cambia lo congelado.
    escribir(panel().querySelectorAll('[data-recibida-linea]')[0], '3');
    boton(panel(), 'Reintentar')?.click();
    await m.esperar();
    const q2 = m.ctl.expectOne(`${INV}/traspasos/tp-1/recibir`);
    expect(q2.request.body).toEqual(q1.request.body);
    expect(q2.request.headers.get('Idempotency-Key')).toBe(clave);
    q2.error(new ProgressEvent('error'));
    await m.esperar();
    boton(panel(), 'Reintentar')?.click();
    await m.esperar();
    const q3 = m.ctl.expectOne(`${INV}/traspasos/tp-1/recibir`);
    expect(q3.request.headers.get('Idempotency-Key')).toBe(clave);
    q3.flush({ ...enviado, estado: 'recibidoParcial', version: 5 });
    await m.esperar();
    expect(panel().querySelector('[data-por-confirmar]')).toBeNull();
  });

  it('respuesta perdida al enviar: lo mismo, con la misma clave', async () => {
    const aut = { ...TRASPASO, estado: 'autorizado', version: 3 };
    const m = await montar();
    await abrirDetalle(m, aut);
    (panel().querySelector('[data-enviar]') as HTMLButtonElement).click();
    await m.esperar();
    (panel().querySelector('[data-confirmar-envio]') as HTMLButtonElement).click();
    await m.esperar();
    const q1 = m.ctl.expectOne(`${INV}/traspasos/tp-1/enviar`);
    q1.error(new ProgressEvent('error'));
    await m.esperar();
    expect(panel().querySelector('[data-por-confirmar]')).not.toBeNull();
    boton(panel(), 'Reintentar')?.click();
    await m.esperar();
    const q2 = m.ctl.expectOne(`${INV}/traspasos/tp-1/enviar`);
    expect(q2.request.headers.get('Idempotency-Key')).toBe(
      q1.request.headers.get('Idempotency-Key'),
    );
    expect(q2.request.body).toEqual(q1.request.body);
  });

  it('revisión 4: un doble envío al recibir manda una sola petición', async () => {
    const m = await montar();
    await abrirDetalle(m, enviado);
    (panel().querySelector('[data-recibir]') as HTMLButtonElement).click();
    await m.esperar();
    escribir(panel().querySelectorAll('[data-recibida-linea]')[0], '2');
    const confirmar = panel().querySelector('[data-confirmar-recepcion]') as HTMLButtonElement;
    confirmar.click();
    confirmar.click();
    await m.esperar();
    expect(m.ctl.match(`${INV}/traspasos/tp-1/recibir`)).toHaveLength(1);
  });

  it('revisión 4: cerrar con Esc una recepción a medias pregunta y no pierde nada hasta confirmar', async () => {
    const m = await montar();
    await abrirDetalle(m, enviado);
    (panel().querySelector('[data-recibir]') as HTMLButtonElement).click();
    await m.esperar();
    escribir(panel().querySelectorAll('[data-recibida-linea]')[0], '2');
    panel().dispatchEvent(
      new KeyboardEvent('keydown', { key: 'Escape', keyCode: 27, bubbles: true, cancelable: true }),
    );
    await m.esperar();
    expect(dialogo().textContent).toContain('Hay una captura sin guardar');
    boton(dialogo(), 'Cancelar')?.click();
    await m.esperar();
    expect(panel()).not.toBeNull();
    panel().dispatchEvent(
      new KeyboardEvent('keydown', { key: 'Escape', keyCode: 27, bubbles: true, cancelable: true }),
    );
    await m.esperar();
    boton(dialogo(), 'Salir y descartar')?.click();
    await m.esperar();
    expect(document.querySelector('.ui-panel-lateral')).toBeNull();
  });

  it('axe: lista, formulario y detalle en recepción', async () => {
    const m = await montar();
    expect(await violacionesAxe(m.el)).toEqual([]);
    await abrirDetalle(m, enviado);
    (panel().querySelector('[data-recibir]') as HTMLButtonElement).click();
    await m.esperar();
    expect(await violacionesAxe(capa())).toEqual([]);
  });
});
