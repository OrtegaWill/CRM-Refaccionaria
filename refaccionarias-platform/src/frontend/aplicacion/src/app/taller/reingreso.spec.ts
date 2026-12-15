import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import { asentar, conSesion, escribir, limpiar } from '../../pruebas/aplicacion';
import { CODIFICADOR_DE_FOTOS } from '@nucleo/taller';
import { ORDEN, RECEPCION, TAL, configurarTaller, permisosTal } from './ayudas-de-prueba';
import { OrdenFicha } from './orden-ficha';
import { ReingresoDePieza } from './reingreso';

/** Datos ficticios: una orden entregada, versión 9, con una balata consumida (2 entregadas, 0.5 devueltas). */
const BASE = `${TAL}/ordenes/o-1`;
const LINEA = {
  lineaId: 'l-rf',
  numero: 1,
  tipo: 'refaccion',
  codigo: 'BAL-77',
  descripcion: 'Balata ficticia',
  unidadMedida: 'PZA',
  almacenId: 'al-1',
  estado: 'realizada',
  presupuestada: 2,
  autorizada: 2,
  reservada: 0,
  porSurtir: 0,
  entregada: 2,
  consumida: 1.5,
  devuelta: 0.5,
  noRequerida: 0,
  cobrada: 1.5,
  sustituyeAId: null,
  sustitutas: [],
};
const MANO = { ...LINEA, lineaId: 'l-mo', tipo: 'manoObra', codigo: 'MO-1' };
const ENTREGA = {
  id: 'e-1',
  lineaId: 'l-rf',
  sentido: 'entrega',
  cantidad: 2,
  tecnicoId: 't-1',
  entregaOriginalId: null,
  motivo: null,
  condicion: null,
  nota: null,
  creadoEn: '2026-12-08T15:00:00Z',
};
const DEVOLUCION = {
  ...ENTREGA,
  id: 'd-1',
  sentido: 'devolucion',
  cantidad: 0.5,
  entregaOriginalId: 'e-1',
};

async function montar() {
  const ctl = configurarTaller();
  await conSesion(ctl, permisosTal('tal.orden.consultar', 'tal.refaccion.devolver'));
  const f = TestBed.createComponent(ReingresoDePieza);
  f.componentRef.setInput('orden', { ...ORDEN, estado: 'entregada', version: 9 });
  const avisos: (number | null)[] = [];
  f.componentInstance.cambiada.subscribe((v) => avisos.push(v));
  f.detectChanges();
  await asentar(f);
  ctl.expectOne(`${BASE}/lineas`).flush({ elementos: [LINEA, MANO] });
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement, avisos };
}
type Montado = Awaited<ReturnType<typeof montar>>;
const pulsar = async (m: Montado, selector: string) => {
  m.el.querySelector<HTMLButtonElement>(selector)!.click();
  await asentar(m.f);
};
const poner = async (m: Montado, selector: string, valor: string) => {
  escribir(m.el.querySelector(selector), valor);
  await asentar(m.f);
};
const elegir = async (m: Montado, selector: string, valor: string) => {
  const s = m.el.querySelector<HTMLSelectElement>(selector)!;
  s.value = valor;
  s.dispatchEvent(new Event('change'));
  await asentar(m.f);
};
async function capturar(m: Montado, cantidad = '1') {
  await elegir(m, '[data-linea]', 'l-rf');
  m.ctl.expectOne(`${BASE}/lineas/l-rf/entregas`).flush({ elementos: [ENTREGA, DEVOLUCION] });
  await asentar(m.f);
  await poner(m, '[data-cantidad]', cantidad);
  await elegir(m, '[data-motivo]', 'sobrante');
  m.el.querySelector<HTMLInputElement>('input[value="vendible"]')!.click();
  await asentar(m.f);
}

describe('Reingreso de pieza (IT-602; SPEC-TAL-004 §6.1 punto 9)', () => {
  afterEach(() => limpiar());

  it('solo ofrece refacciones consumidas y calcula lo entregado sin devolver', async () => {
    const m = await montar();
    const opciones = [...m.el.querySelectorAll('[data-linea] option')].map((o) => o.textContent);
    expect(opciones.join('|')).toContain('BAL-77');
    expect(opciones.join('|')).not.toContain('MO-1');
    await elegir(m, '[data-linea]', 'l-rf');
    m.ctl.expectOne(`${BASE}/lineas/l-rf/entregas`).flush({ elementos: [ENTREGA, DEVOLUCION] });
    await asentar(m.f);
    expect(m.el.textContent).toContain('entregadas sin devolver 1.5');
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('manda el cuerpo exacto con la versión de la orden y reingresoId', async () => {
    const m = await montar();
    await capturar(m, '1.5');
    await pulsar(m, '[data-confirmar-reingreso]');
    const r = m.ctl.expectOne(`${BASE}/reingresos`);
    expect(r.request.headers.get('Idempotency-Key')).toBeTruthy();
    const { reingresoId, ...resto } = r.request.body;
    expect(reingresoId).toMatch(/^[0-9a-f-]{36}$/);
    expect(resto).toEqual({
      lineaId: 'l-rf',
      entregaOriginalId: 'e-1',
      cantidad: 1.5,
      condicion: 'vendible',
      motivo: 'sobrante',
      version: 9,
    });
    r.flush(
      {
        reingresoId,
        lineaId: 'l-rf',
        movimientoId: 'm-1',
        cantidad: 1.5,
        consumida: 0,
        cobrada: 1.5,
        devuelta: 1.5,
        reingresable: 0,
        estadoOrden: 'entregada',
        version: 10,
      },
      { status: 201, statusText: 'Created' },
    );
    await asentar(m.f);
    m.ctl.expectOne(`${BASE}/lineas`).flush({ elementos: [] });
    await asentar(m.f);
    expect(m.avisos).toEqual([10]);
    expect(m.el.querySelector('[data-reingreso-hecho]')!.textContent).toContain('1.5');
  });

  it('«1,5» no se acepta ni pasa de lo entregado sin devolver', async () => {
    const m = await montar();
    await capturar(m, '1,5');
    await pulsar(m, '[data-confirmar-reingreso]');
    expect(m.el.querySelector('[data-error-captura]')!.textContent).toContain('punto decimal');
    await poner(m, '[data-cantidad]', '1.6');
    await pulsar(m, '[data-confirmar-reingreso]');
    expect(m.el.querySelector('[data-error-captura]')!.textContent).toContain('BR-TAL-009');
    m.ctl.expectNone(`${BASE}/reingresos`);
  });

  it('sin devolución en ventas: enseña el máximo que manda el servidor', async () => {
    const m = await montar();
    await capturar(m);
    await pulsar(m, '[data-confirmar-reingreso]');
    m.ctl.expectOne(`${BASE}/reingresos`).flush(
      {
        codigo: 'tal.reingreso.sin_devolucion',
        mensaje: 'Texto distinto del servidor.',
        maximo: 0.25,
      },
      { status: 422, statusText: 'x' },
    );
    await asentar(m.f);
    const aviso = m.el.querySelector('[data-error-reingreso]')!.textContent!;
    expect(aviso).toContain('Primero registra la devolución en ventas.');
    expect(aviso).not.toContain('Texto distinto del servidor.');
    expect(aviso).toContain('0.25');
  });

  it('respuesta perdida de algo que sí se guardó: se repite igual y el 409 ya_registrada lo da por hecho', async () => {
    const m = await montar();
    await capturar(m);
    await pulsar(m, '[data-confirmar-reingreso]');
    const r1 = m.ctl.expectOne(`${BASE}/reingresos`);
    const clave = r1.request.headers.get('Idempotency-Key');
    r1.error(new ProgressEvent('error'), { status: 0 });
    await asentar(m.f);
    expect(m.el.querySelector('[data-por-confirmar]')).not.toBeNull();
    expect(m.el.querySelector<HTMLButtonElement>('[data-cerrar-reingreso]')!.disabled).toBe(true);
    await pulsar(m, '[data-repetir-envio]');
    const r2 = m.ctl.expectOne(`${BASE}/reingresos`);
    expect(r2.request.headers.get('Idempotency-Key')).toBe(clave);
    expect(r2.request.body).toEqual(r1.request.body);
    r2.flush(
      { codigo: 'tal.entrega_refaccion.ya_registrada', mensaje: 'x' },
      { status: 409, statusText: 'x' },
    );
    await asentar(m.f);
    m.ctl.expectOne(`${BASE}/lineas`).flush({ elementos: [LINEA] });
    await asentar(m.f);
    expect(m.el.querySelector('[data-reingreso-hecho]')).not.toBeNull();
    expect(m.avisos).toEqual([null]);
  });

  it('la acción «reingresar» de la ficha ya no sale deshabilitada y abre el reingreso', async () => {
    const codificador = {
      decodificar: async () => ({ ancho: 10, alto: 10 }),
      aJpeg: async () => new Blob([new Uint8Array([0xff, 0xd8])], { type: 'image/jpeg' }),
    };
    const ctl = configurarTaller('o-1', [{ provide: CODIFICADOR_DE_FOTOS, useValue: codificador }]);
    await conSesion(ctl, permisosTal('tal.orden.consultar', 'tal.refaccion.devolver'));
    const f = TestBed.createComponent(OrdenFicha);
    f.detectChanges();
    ctl
      .expectOne(`${TAL}/ordenes/o-1`)
      .flush({ ...ORDEN, estado: 'entregada', sinAceptacion: false, acciones: ['reingresar'] });
    await asentar(f);
    ctl.expectOne(`${TAL}/ordenes/o-1/recepcion`).flush(RECEPCION);
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    const b = el.querySelector<HTMLButtonElement>('[data-accion="reingresar"]')!;
    expect(b.disabled).toBe(false);
    expect(el.querySelector('app-taller-recomendaciones-anteriores')).toBeNull();
    b.click();
    await asentar(f);
    expect(el.querySelector('[data-reingreso]')).not.toBeNull();
    ctl.expectOne(`${BASE}/lineas`).flush({ elementos: [LINEA] });
    await asentar(f);
    expect(el.querySelector('[data-linea]')).not.toBeNull();
  });
});
