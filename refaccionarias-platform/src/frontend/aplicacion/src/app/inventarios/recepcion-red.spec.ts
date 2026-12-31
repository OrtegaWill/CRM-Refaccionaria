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
import { INV, elegirOpcion, responderAlmacenes } from '../../pruebas/inv';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { RecepcionRed } from './recepcion-red';

const URL = `${INV}/traspasos-entrantes?pagina=1&tamano=50`;
const DETALLE = `${INV}/traspasos-entrantes/te-1`;
const RECIBIR = `${DETALLE}/recibir`;
const L1 = {
  id: 'tel-1',
  conceptoId: 'c-1',
  codigo: 'COD-001',
  nombre: 'Concepto de prueba uno',
  cantidadEnviada: 5,
  cantidadRecibida: 0,
  cantidadDanada: 0,
  enTransito: 5,
};
const ENTRANTE = {
  id: 'te-1',
  folio: 'TR-0007',
  sucursalOrigenId: 'su-2',
  solicitudId: null,
  almacenDestinoId: 'al-1',
  estado: 'enviado',
  motivo: 'Motivo ficticio',
  enviadoEn: '2026-12-01T10:00:00-06:00',
  recibidoEn: '2026-12-01T10:05:00-06:00',
  lineas: [L1],
  version: 4,
};
const SUCURSALES = [{ id: 'su-2', nombre: 'Sucursal Ficticia Sur' }];
const RECIBE = ['inv.traspaso.recibir', 'inv.existencia.consultar'];
const panel = () => document.querySelector('.ui-panel-lateral') as HTMLElement;
const campo = (etiqueta: string) => campoPorEtiqueta(panel(), etiqueta);

async function montar(p = RECIBE, filas: object[] = [ENTRANTE]) {
  const ctl = configurar();
  await conSesion(ctl, permisos(...p));
  const f = TestBed.createComponent(RecepcionRed);
  f.detectChanges();
  ctl.expectOne(`${INV}/sucursales-red`).flush(SUCURSALES);
  if (p.includes('inv.traspaso.recibir')) ctl.expectOne(URL).flush(pagina(filas));
  const esperar = () => asentar(f);
  await esperar();
  return { f, ctl, el: f.nativeElement as HTMLElement, esperar };
}

async function abrir(m: Awaited<ReturnType<typeof montar>>, t: object = ENTRANTE) {
  boton(m.el, 'Recibir traspaso TR-0007')?.click();
  await m.esperar();
  responderAlmacenes(m.ctl);
  m.ctl.expectOne(DETALLE).flush(t);
  await m.esperar();
}

async function enviar(m: Awaited<ReturnType<typeof montar>>) {
  (panel().querySelector('[data-recibir]') as HTMLButtonElement).click();
  await m.esperar();
}

describe('Traspasos por recibir (IT-465; SPEC-INV-003 §5.1, AC-INV-12, US-INV-020)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('lista con la sucursal de origen y pasa axe', async () => {
    const m = await montar();
    expect(m.el.textContent).toContain('Sucursal Ficticia Sur');
    expect(m.el.textContent).toContain('Por recibir');
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('estado vacío', async () => {
    const v = await montar(RECIBE, []);
    expect(v.el.textContent).toContain('No hay traspasos por recibir con ese filtro');
  });

  it('sin permiso lo dice', async () => {
    const s = await montar(['inv.existencia.consultar']);
    expect(s.el.textContent).toContain('No tiene permiso para recibir traspasos');
  });

  it('el detalle pasa axe con la captura abierta', async () => {
    const m = await montar();
    await abrir(m);
    expect(campo('En buen estado de COD-001')).not.toBeNull();
    expect(await violacionesAxe(panel())).toEqual([]);
  });

  const CON_COSTO = { ...ENTRANTE, lineas: [{ ...L1, costoEnvio: 2417.63 }] };

  it('el costo de envío no se ve sin cat.costo.consultar aunque llegue', async () => {
    const sin = await montar();
    await abrir(sin, CON_COSTO);
    expect(panel().textContent).not.toContain('2,417.63');
    expect(panel().textContent).not.toContain('Costo de envío');
  });

  it('con cat.costo.consultar el costo de envío sí se ve', async () => {
    const con = await montar([...RECIBE, 'cat.costo.consultar']);
    await abrir(con, CON_COSTO);
    expect(panel().textContent).toContain('Costo de envío');
    expect(panel().textContent).toContain('2,417.63');
  });

  it('recibir con daño: cuerpo exacto, clave de idempotencia y nueva recepcionId tras registrar', async () => {
    const m = await montar();
    await abrir(m);
    escribir(campo('En buen estado de COD-001'), '3');
    escribir(campo('Dañado de COD-001'), '1');
    await m.esperar();
    await enviar(m);
    const q = m.ctl.expectOne(RECIBIR);
    expect(q.request.body).toEqual({
      recepcionId: expect.stringMatching(/^[0-9a-f-]{36}$/),
      lineas: [{ lineaId: 'tel-1', cantidadRecibida: 3, cantidadDanada: 1 }],
      version: 4,
    });
    expect(q.request.headers.get('Idempotency-Key')).toBeTruthy();
    const primera = (q.request.body as { recepcionId: string }).recepcionId;
    q.flush({
      ...ENTRANTE,
      estado: 'recibidoParcial',
      version: 5,
      lineas: [{ ...L1, cantidadRecibida: 3, cantidadDanada: 1, enTransito: 1 }],
    });
    await m.esperar();
    expect(panel().textContent).toContain('Recibido parcial');
    escribir(campo('En buen estado de COD-001'), '1');
    await m.esperar();
    await enviar(m);
    const r = m.ctl.expectOne(RECIBIR);
    expect(r.request.body).toEqual({
      recepcionId: expect.not.stringMatching(primera),
      lineas: [{ lineaId: 'tel-1', cantidadRecibida: 1 }],
      version: 5,
    });
  });

  it('sin almacén de destino hay que elegirlo y viaja almacenId', async () => {
    const m = await montar();
    await abrir(m, { ...ENTRANTE, almacenDestinoId: null });
    escribir(campo('En buen estado de COD-001'), '5');
    await m.esperar();
    await enviar(m);
    m.ctl.expectNone(RECIBIR);
    expect(panel().textContent).toContain('Elija el almacén que recibe');
    await elegirOpcion(m.esperar, panel(), 'Almacén que recibe', 'AL1');
    await enviar(m);
    expect(m.ctl.expectOne(RECIBIR).request.body).toEqual({
      recepcionId: expect.any(String),
      almacenId: 'al-1',
      lineas: [{ lineaId: 'tel-1', cantidadRecibida: 5 }],
      version: 4,
    });
  });

  it('nada que recibir, coma decimal y más de lo que falta no envían', async () => {
    const m = await montar();
    await abrir(m);
    await enviar(m);
    expect(panel().textContent).toContain('No hay nada que recibir');
    escribir(campo('En buen estado de COD-001'), '1,5');
    await m.esperar();
    await enviar(m);
    expect(panel().textContent).toContain('punto decimal');
    escribir(campo('En buen estado de COD-001'), '4');
    escribir(campo('Dañado de COD-001'), '2');
    await m.esperar();
    await enviar(m);
    expect(panel().textContent).toContain('no puede pasar de lo que falta por llegar');
    escribir(campo('En buen estado de COD-001'), '-1');
    escribir(campo('Dañado de COD-001'), '');
    await m.esperar();
    await enviar(m);
    m.ctl.expectNone(RECIBIR);
  });

  it('0.1 + 0.2 contra 0.3 pendiente sí cabe; 0.1 + 0.3 no', async () => {
    const m = await montar();
    await abrir(m, { ...ENTRANTE, lineas: [{ ...L1, cantidadEnviada: 0.3, enTransito: 0.3 }] });
    escribir(campo('En buen estado de COD-001'), '0.1');
    escribir(campo('Dañado de COD-001'), '0.3');
    await m.esperar();
    await enviar(m);
    m.ctl.expectNone(RECIBIR);
    escribir(campo('Dañado de COD-001'), '0.2');
    await m.esperar();
    await enviar(m);
    expect(m.ctl.expectOne(RECIBIR).request.body).toMatchObject({
      lineas: [{ cantidadRecibida: 0.1, cantidadDanada: 0.2 }],
    });
  });

  it('respuesta perdida: el reintento sale con el mismo cuerpo y la misma clave, sin recalcular', async () => {
    const m = await montar();
    await abrir(m);
    escribir(campo('En buen estado de COD-001'), '2');
    await m.esperar();
    await enviar(m);
    const q = m.ctl.expectOne(RECIBIR);
    q.error(new ProgressEvent('error'));
    await m.esperar();
    expect(panel().querySelector('[data-por-confirmar]')).not.toBeNull();
    expect(campo('En buen estado de COD-001')?.disabled).toBe(true);
    (panel().querySelector('[data-reintentar]') as HTMLButtonElement).click();
    await m.esperar();
    const r = m.ctl.expectOne(RECIBIR);
    expect(r.request.body).toEqual(q.request.body);
    expect(r.request.headers.get('Idempotency-Key')).toBe(q.request.headers.get('Idempotency-Key'));
  });

  it('409 de versión: relee, lo dice y no reenvía solo', async () => {
    const m = await montar();
    await abrir(m);
    escribir(campo('En buen estado de COD-001'), '2');
    await m.esperar();
    await enviar(m);
    m.ctl
      .expectOne(RECIBIR)
      .flush({ codigo: 'core.version_obsoleta' }, { status: 409, statusText: 'x' });
    await m.esperar();
    m.ctl
      .expectOne(DETALLE)
      .flush({ ...ENTRANTE, version: 5, lineas: [{ ...L1, cantidadRecibida: 4, enTransito: 1 }] });
    await m.esperar();
    expect(panel().querySelector('[data-error]')?.textContent).toContain('Otra persona cambió');
    m.ctl.expectNone(RECIBIR);
  });

  it('errores del servidor en español: aún no llega y ya registrada', async () => {
    const m = await montar();
    await abrir(m);
    escribir(campo('En buen estado de COD-001'), '2');
    await m.esperar();
    await enviar(m);
    m.ctl
      .expectOne(RECIBIR)
      .flush({ codigo: 'inv.traspaso.aun_no_llega' }, { status: 409, statusText: 'x' });
    await m.esperar();
    expect(panel().querySelector('[data-error]')?.textContent).toContain(
      'todavía no llega a esta sucursal. Espere a que se sincronice e inténtelo de nuevo',
    );
    await enviar(m);
    m.ctl
      .expectOne(RECIBIR)
      .flush({ codigo: 'inv.recepcion.ya_registrada' }, { status: 409, statusText: 'x' });
    await m.esperar();
    m.ctl.expectOne(DETALLE).flush(ENTRANTE);
    await m.esperar();
    expect(panel().querySelector('[data-error]')?.textContent).toContain('ya estaba registrada');
  });

  it('un traspaso recibido o cerrado no ofrece captura', async () => {
    const m = await montar();
    await abrir(m, { ...ENTRANTE, estado: 'cerrado' });
    expect(panel().querySelector('[data-recibir]')).toBeNull();
  });
});
