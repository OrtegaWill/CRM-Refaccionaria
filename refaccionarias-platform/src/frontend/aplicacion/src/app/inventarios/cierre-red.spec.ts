import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  asentar,
  boton,
  campoPorEtiqueta,
  conSesion,
  configurar,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { INV, responderAlmacenes } from '../../pruebas/inv';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { CierreRed } from './cierre-red';
import { diferenciaDeLinea, hayDiferencia } from './cierre-red-detalle';

const URL = `${INV}/traspasos?pagina=1&tamano=50&estado=enviado&destino=sucursal`;
const DETALLE = `${INV}/traspasos/tr-1`;
const L1 = {
  id: 'tl-1',
  conceptoId: 'c-1',
  codigo: 'COD-001',
  nombre: 'Concepto de prueba uno',
  cantidadSolicitada: 5,
  cantidadEnviada: 5,
  cantidadRecibida: 5,
  cantidadDanada: 0,
  diferencia: 0,
};
const TRASPASO = {
  id: 'tr-1',
  folio: 'TR-0001',
  almacenOrigenId: 'al-1',
  almacenDestinoId: null,
  sucursalDestinoId: 'su-2',
  solicitudId: null,
  estado: 'recibido',
  motivo: null,
  solicitadoPor: { id: 'u-1', nombre: 'Usuaria de prueba' },
  autorizadoPor: null,
  enviadoPor: { id: 'u-1', nombre: 'Usuaria de prueba' },
  enviadoEn: '2026-12-01T10:00:00-06:00',
  cerradoEn: null,
  ajusteId: null,
  lineas: [L1],
  version: 6,
};
const SUCURSALES = [{ id: 'su-2', nombre: 'Sucursal Ficticia Sur' }];
const TODOS = ['inv.traspaso.solicitar', 'inv.traspaso.autorizar', 'inv.existencia.consultar'];
const panel = () => document.querySelector('.ui-panel-lateral') as HTMLElement;

async function montar(p = TODOS, filas: object[] = [TRASPASO]) {
  const ctl = configurar();
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(CierreRed);
  f.detectChanges();
  ctl.expectOne(`${INV}/sucursales-red`).flush(SUCURSALES);
  responderAlmacenes(ctl);
  if (p.some((x) => x.startsWith('inv.traspaso'))) ctl.expectOne(URL).flush(pagina(filas));
  const esperar = () => asentar(f);
  await esperar();
  return { f, ctl, el: f.nativeElement as HTMLElement, esperar };
}

async function abrir(m: Awaited<ReturnType<typeof montar>>, t: object = TRASPASO) {
  boton(m.el, 'Dar seguimiento al traspaso TR-0001')?.click();
  await m.esperar();
  m.ctl.expectOne(DETALLE).flush(t);
  await m.esperar();
}

const pulsar = async (m: Awaited<ReturnType<typeof montar>>, atributo: string) => {
  (panel().querySelector(`[${atributo}]`) as HTMLButtonElement).click();
  await m.esperar();
};

describe('La diferencia al cerrar (IT-465; SPEC-INV-003 §6.6-6.7, AC-INV-12)', () => {
  const l = (e: number, r: number) => ({ cantidadEnviada: e, cantidadRecibida: r });

  it('enviado menos recibido, con decimales exactos', () => {
    expect(diferenciaDeLinea(l(5, 3))).toBe(2);
    expect(diferenciaDeLinea(l(0.3, 0.1 + 0.2))).toBe(0);
    expect(diferenciaDeLinea(l(0.3, 0.1))).toBe(0.2);
  });

  it('casos negativos: lo recibido de más no compensa a otra línea ni da diferencia', () => {
    expect(diferenciaDeLinea(l(2, 3))).toBe(0);
    const base = {
      id: 'x',
      conceptoId: 'c',
      codigo: 'A',
      nombre: 'A',
      cantidadSolicitada: 0,
      cantidadDanada: 0,
      diferencia: 0,
    };
    expect(
      hayDiferencia([
        { ...base, ...l(2, 3) },
        { ...base, ...l(4, 4) },
      ]),
    ).toBe(false);
    expect(
      hayDiferencia([
        { ...base, ...l(2, 3) },
        { ...base, ...l(4, 3.9999) },
      ]),
    ).toBe(true);
    expect(hayDiferencia([])).toBe(false);
  });

  it('sin nada recibido la diferencia es todo lo enviado; lo dañado queda dentro de la diferencia', () => {
    expect(diferenciaDeLinea(l(5, 0))).toBe(5);
    expect(diferenciaDeLinea({ ...l(5, 3), cantidadDanada: 1 } as never)).toBe(2);
  });
});

describe('Seguimiento de traspasos a sucursal (IT-465; SPEC-INV-003 §5.1, AC-INV-12, US-INV-020)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('pide solo los de sucursal (destino=sucursal: el total cuenta lo mismo que se lista) y pasa axe', async () => {
    // La URL de `montar` ya lleva destino=sucursal: el servidor filtra; la pantalla muestra lo que llega, sin quitar nada.
    const m = await montar(TODOS, [TRASPASO]);
    expect(m.el.textContent).toContain('TR-0001');
    expect(m.el.textContent).toContain('1 traspaso');
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('estado vacío y sin permiso', async () => {
    const v = await montar(TODOS, []);
    expect(v.el.textContent).toContain('No hay traspasos a sucursal con ese estado');
  });

  it('sin permiso lo dice', async () => {
    const s = await montar(['inv.existencia.consultar']);
    expect(s.el.textContent).toContain('No tiene permiso para dar seguimiento');
  });

  it('cierre sin diferencia: manda solo la versión, sin motivo, y pasa axe', async () => {
    const m = await montar();
    await abrir(m);
    expect(panel().querySelector('[data-sin-diferencia]')).not.toBeNull();
    expect(await violacionesAxe(panel())).toEqual([]);
    await pulsar(m, 'data-cerrar-traspaso');
    const q = m.ctl.expectOne(`${DETALLE}/cerrar`);
    expect(q.request.body).toEqual({ version: 6 });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    q.flush({ ...TRASPASO, estado: 'cerrado', cerradoEn: '2026-12-02T10:00:00-06:00', version: 7 });
    await m.esperar();
    expect(panel().textContent).toContain('Cerrado');
    expect(panel().querySelector('[data-cerrar-traspaso]')).toBeNull();
  });

  it('cierre con diferencia: pide el motivo, lo manda y explica el ajuste de merma', async () => {
    const m = await montar();
    await abrir(m, {
      ...TRASPASO,
      estado: 'recibidoParcial',
      lineas: [{ ...L1, cantidadRecibida: 3 }],
    });
    expect(panel().querySelector('[data-diferencia]')?.textContent).toContain('2');
    expect(panel().querySelector('[data-con-diferencia]')).not.toBeNull();
    await pulsar(m, 'data-cerrar-traspaso');
    m.ctl.expectNone(`${DETALLE}/cerrar`);
    expect(panel().textContent).toContain('Con diferencia, escriba el motivo del cierre');
    escribir(campoPorEtiqueta(panel(), 'Motivo del cierre'), 'Faltaron dos piezas en la caja');
    await m.esperar();
    await pulsar(m, 'data-cerrar-traspaso');
    const q = m.ctl.expectOne(`${DETALLE}/cerrar`);
    expect(q.request.body).toEqual({ motivo: 'Faltaron dos piezas en la caja', version: 6 });
    q.flush({
      ...TRASPASO,
      estado: 'cerrado',
      ajusteId: 'aj-1',
      version: 7,
      lineas: [{ ...L1, cantidadRecibida: 3 }],
    });
    await m.esperar();
    expect(panel().querySelector('[data-ajuste]')?.textContent).toContain('rechaza y se concilia');
  });

  it('el motivo no viaja si no hay diferencia aunque se hubiera escrito', async () => {
    const m = await montar();
    await abrir(m);
    expect(campoPorEtiqueta(panel(), 'Motivo del cierre')).toBeNull();
    await pulsar(m, 'data-cerrar-traspaso');
    expect(m.ctl.expectOne(`${DETALLE}/cerrar`).request.body).not.toHaveProperty('motivo');
  });

  it('un motivo ya escrito no viaja si, al releer, la diferencia desapareció', async () => {
    const m = await montar();
    await abrir(m, {
      ...TRASPASO,
      estado: 'recibidoParcial',
      lineas: [{ ...L1, cantidadRecibida: 3 }],
    });
    escribir(campoPorEtiqueta(panel(), 'Motivo del cierre'), 'Faltaron dos piezas');
    await m.esperar();
    await pulsar(m, 'data-cerrar-traspaso');
    m.ctl
      .expectOne(`${DETALLE}/cerrar`)
      .flush({ codigo: 'core.version_obsoleta' }, { status: 409, statusText: 'x' });
    await m.esperar();
    m.ctl.expectOne(DETALLE).flush({ ...TRASPASO, version: 7 });
    await m.esperar();
    await pulsar(m, 'data-cerrar-traspaso');
    expect(m.ctl.expectOne(`${DETALLE}/cerrar`).request.body).toEqual({ version: 7 });
  });

  it('el 422 de motivo y el 409 de transición salen en español', async () => {
    const m = await montar();
    await abrir(m);
    await pulsar(m, 'data-cerrar-traspaso');
    m.ctl
      .expectOne(`${DETALLE}/cerrar`)
      .flush({ codigo: 'inv.traspaso.motivo_requerido' }, { status: 422, statusText: 'x' });
    await m.esperar();
    expect(panel().querySelector('[data-error]')?.textContent).toContain('escriba el motivo');
    await pulsar(m, 'data-cerrar-traspaso');
    m.ctl
      .expectOne(`${DETALLE}/cerrar`)
      .flush({ codigo: 'inv.traspaso.transicion_invalida' }, { status: 409, statusText: 'x' });
    await m.esperar();
    expect(panel().querySelector('[data-error]')?.textContent).toContain(
      'no es válida en el estado',
    );
  });

  it('cerrar pide inv.traspaso.autorizar: con solo solicitar no aparece', async () => {
    const m = await montar(['inv.traspaso.solicitar']);
    await abrir(m);
    expect(panel().querySelector('[data-cerrar-traspaso]')).toBeNull();
  });

  it('enviar parcial: una cantidad por línea, sin ceros, con clave de idempotencia', async () => {
    const m = await montar();
    await abrir(m, {
      ...TRASPASO,
      estado: 'autorizado',
      version: 3,
      lineas: [
        { ...L1, cantidadEnviada: 0, cantidadRecibida: 0 },
        { ...L1, id: 'tl-2', codigo: 'COD-002', cantidadEnviada: 0, cantidadRecibida: 0 },
      ],
    });
    escribir(campoPorEtiqueta(panel(), 'Cantidad a enviar de COD-001'), '2');
    escribir(campoPorEtiqueta(panel(), 'Cantidad a enviar de COD-002'), '0');
    await m.esperar();
    await pulsar(m, 'data-enviar-parcial');
    const q = m.ctl.expectOne(`${DETALLE}/enviar`);
    expect(q.request.body).toEqual({ lineas: [{ lineaId: 'tl-1', cantidad: 2 }], version: 3 });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
  });

  it('enviar parcial: más de lo solicitado, coma y todo en cero no envían', async () => {
    const m = await montar();
    await abrir(m, {
      ...TRASPASO,
      estado: 'autorizado',
      version: 3,
      lineas: [{ ...L1, cantidadEnviada: 0 }],
    });
    escribir(campoPorEtiqueta(panel(), 'Cantidad a enviar de COD-001'), '6');
    await m.esperar();
    await pulsar(m, 'data-enviar-parcial');
    expect(panel().textContent).toContain('No se puede enviar más de lo solicitado');
    escribir(campoPorEtiqueta(panel(), 'Cantidad a enviar de COD-001'), '1,5');
    await m.esperar();
    await pulsar(m, 'data-enviar-parcial');
    expect(panel().textContent).toContain('punto decimal');
    escribir(campoPorEtiqueta(panel(), 'Cantidad a enviar de COD-001'), '0');
    await m.esperar();
    await pulsar(m, 'data-enviar-parcial');
    expect(panel().textContent).toContain('No hay nada que enviar');
    m.ctl.expectNone(`${DETALLE}/enviar`);
  });

  it('enviar pide inv.traspaso.solicitar: con solo autorizar no aparece', async () => {
    const m = await montar(['inv.traspaso.autorizar']);
    await abrir(m, { ...TRASPASO, estado: 'autorizado', lineas: [{ ...L1, cantidadEnviada: 0 }] });
    expect(panel().querySelector('[data-enviar-parcial]')).toBeNull();
  });

  it('respuesta perdida al cerrar: el reintento sale con el mismo cuerpo y la misma clave', async () => {
    const m = await montar();
    await abrir(m);
    await pulsar(m, 'data-cerrar-traspaso');
    const q = m.ctl.expectOne(`${DETALLE}/cerrar`);
    q.error(new ProgressEvent('error'));
    await m.esperar();
    expect(panel().querySelector('[data-por-confirmar]')).not.toBeNull();
    expect((panel().querySelector('[data-cerrar-traspaso]') as HTMLButtonElement).disabled).toBe(
      true,
    );
    await pulsar(m, 'data-reintentar');
    const r = m.ctl.expectOne(`${DETALLE}/cerrar`);
    expect(r.request.body).toEqual(q.request.body);
    expect(r.request.headers.get('Idempotency-Key')).toBe(q.request.headers.get('Idempotency-Key'));
  });

  it('409 de versión: relee, lo dice y no reenvía solo', async () => {
    const m = await montar();
    await abrir(m);
    await pulsar(m, 'data-cerrar-traspaso');
    m.ctl
      .expectOne(`${DETALLE}/cerrar`)
      .flush({ codigo: 'core.version_obsoleta' }, { status: 409, statusText: 'x' });
    await m.esperar();
    m.ctl.expectOne(DETALLE).flush({ ...TRASPASO, version: 7 });
    await m.esperar();
    expect(panel().querySelector('[data-error]')?.textContent).toContain('Otra persona cambió');
    m.ctl.expectNone(`${DETALLE}/cerrar`);
  });

  describe('a 1280×720 el panel amplio no se desplaza a lo ancho (IT-1332)', () => {
    // jsdom no calcula diseño (scrollWidth y clientWidth valen 0): se comprueba lo que hace caber la tabla. Medido en
    // Chromium con este mismo DOM y CSS, con la columna «Enviar» y los productos del manual: antes 593 px de tabla y
    // scrollWidth 613 > 600; con esto, mínimo 502 px y sin desplazamiento.
    const MANUAL = [
      { ...L1, codigo: 'TVN-1008', nombre: 'Tambor de freno 16.5 x 8 5/8 in 10 birlos Torvanta' },
      {
        ...L1,
        id: 'tl-2',
        codigo: 'KLM-1015',
        nombre: 'Amortiguador de cabina ojo-perno 310 mm Kalmeda',
      },
    ].map((l) => ({ ...l, cantidadSolicitada: 3, cantidadEnviada: 0, cantidadRecibida: 0 }));

    /** El relleno horizontal que gana en la celda: el de la última regla que lo declara y le aplica. */
    const rellenoEnLinea = (celda: Element): string => {
      let gana = '';
      for (const hoja of [...document.styleSheets])
        for (const regla of [...hoja.cssRules]) {
          if (!(regla instanceof CSSStyleRule) || !celda.matches(regla.selectorText)) continue;
          const enLinea = regla.style.getPropertyValue('padding-inline');
          const todo = regla.style.getPropertyValue('padding').split(' ');
          if (enLinea) gana = enLinea;
          else if (todo[0]) gana = todo[1] ?? todo[0];
        }
      return gana;
    };
    const ajuste = (celda: Element) => getComputedStyle(celda).overflowWrap;

    it('autorizado, con «Enviar»: relleno compacto y el producto y la cantidad parten un código largo', async () => {
      const m = await montar();
      await abrir(m, { ...TRASPASO, estado: 'autorizado', lineas: MANUAL });
      const tabla = panel().querySelector('[data-lineas]') as HTMLTableElement;
      expect(tabla.querySelectorAll('thead th').length).toBe(7);
      for (const celda of tabla.querySelectorAll('th, td'))
        expect(rellenoEnLinea(celda)).toBe('var(--space-2)');
      const [producto, ...resto] = [...tabla.querySelectorAll('[data-linea]')[0].children];
      const enviar = resto.pop() as Element;
      expect(enviar.querySelector('ui-campo')).not.toBeNull();
      expect(ajuste(producto)).toBe('anywhere');
      expect(ajuste(enviar)).toBe('anywhere');
      // Las cifras no se parten.
      for (const cifra of resto) expect(ajuste(cifra)).toBe('normal');
    });

    it('enviado, cerrando con diferencia y motivo: el mismo ajuste', async () => {
      const m = await montar();
      await abrir(m, {
        ...TRASPASO,
        estado: 'enviado',
        lineas: MANUAL.map((l) => ({ ...l, cantidadEnviada: 3 })),
      });
      escribir(
        campoPorEtiqueta(panel(), 'Motivo del cierre'),
        'Mercancía extraviada en el traslado',
      );
      await m.esperar();
      const tabla = panel().querySelector('[data-lineas]') as HTMLTableElement;
      expect(tabla.querySelectorAll('thead th').length).toBe(6);
      for (const celda of tabla.querySelectorAll('th, td'))
        expect(rellenoEnLinea(celda)).toBe('var(--space-2)');
      expect(ajuste(tabla.querySelector('[data-linea] td') as Element)).toBe('anywhere');
    });
  });

  it('nunca muestra costos', async () => {
    const m = await montar();
    await abrir(m);
    expect(panel().textContent).not.toMatch(/costo/i);
  });
});
