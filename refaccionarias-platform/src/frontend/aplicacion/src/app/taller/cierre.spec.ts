import { TestBed } from '@angular/core/testing';
import { ConexionServicio } from '@nucleo/conexion/conexion.servicio';
import { violacionesAxe } from '@ui/pruebas/axe';
import { API, asentar, boton, conSesion, escribir, limpiar } from '../../pruebas/aplicacion';
import { ORDEN, TAL, configurarTaller, permisosTal } from './ayudas-de-prueba';
import { CierreDeLaOrden, type DestinoDeCierre } from './cierre';

const URL = `${TAL}/ordenes/o-1`;
const EN_CALIDAD = {
  ...ORDEN,
  estado: 'enControlCalidad',
  acciones: ['cerrar', 'registrarCalidad'],
  version: 14,
};
const PERMISOS = ['tal.orden.consultar', 'tal.orden.cerrar', 'tal.importe.consultar'];

const linea = (extra = {}) => ({
  lineaId: 'l-1',
  tipo: 'refaccion',
  estado: 'realizada',
  autorizada: 3,
  consumida: 2,
  aCobrar: 2,
  noCobrada: 0,
  importe: 1000,
  ...extra,
});
const CONDICIONES = {
  cumple: true,
  condiciones: [
    { condicion: 'actividades-abiertas', cumple: true },
    { condicion: 'calidad-sin-aprobar', cumple: true },
  ],
  lineas: [linea()],
  documento: { subtotal: 1000, impuestos: 160, total: 1160 },
  anticipos: [{ anticipoId: 'an-1', folio: 'AN-7', saldo: 2000, aAplicar: 1160 }],
  porPagar: 0,
  version: 14,
};
const NOMBRES = {
  elementos: [{ lineaId: 'l-1', codigo: 'BAL-1', descripcion: 'Balata', estado: 'realizada' }],
};
const CERRADA = {
  cierreId: 'x',
  estado: 'listaEntrega',
  documento: { id: 'd-1', folio: 'V-000009', total: 1160, saldoPorPagar: 0 },
  anticiposAplicados: [{ anticipoId: 'an-1', importe: 1160 }],
  advertencias: ['tal.cierre.anticipo_por_devolver'],
  version: 15,
};

async function montar(o: { condiciones?: object; permisos?: string[] } = {}) {
  const ctl = configurarTaller();
  await conSesion(ctl, permisosTal(...(o.permisos ?? PERMISOS)));
  const f = TestBed.createComponent(CierreDeLaOrden);
  f.componentRef.setInput('orden', EN_CALIDAD);
  const versiones: (number | null)[] = [];
  const destinos: DestinoDeCierre[] = [];
  f.componentInstance.cambiada.subscribe((v) => versiones.push(v));
  f.componentInstance.ir.subscribe((d) => destinos.push(d));
  f.detectChanges();
  await asentar(f);
  const m = { f, ctl, el: f.nativeElement as HTMLElement, versiones, destinos };
  await leer(m, o.condiciones ?? CONDICIONES);
  return m;
}
type Montada = Awaited<ReturnType<typeof montar>>;

async function leer(m: Pick<Montada, 'f' | 'ctl'>, condiciones: object) {
  m.ctl.expectOne(`${URL}/condiciones-cierre`).flush(condiciones);
  await asentar(m.f);
  m.ctl.expectOne(`${URL}/lineas`).flush(NOMBRES);
  await asentar(m.f);
  const c = condiciones as { condiciones: { cumple: boolean; actividades?: string[] }[] };
  if (c.condiciones.some((x) => !x.cumple && x.actividades)) {
    m.ctl
      .expectOne(`${URL}/actividades`)
      .flush({ elementos: [{ id: 'ac-1', descripcion: 'Cambiar balatas' }] });
    await asentar(m.f);
  }
}
const botonCerrar = (m: Montada) => m.el.querySelector<HTMLButtonElement>('[data-cerrar]');
async function pulsar(m: Montada, selector: string) {
  m.el.querySelector<HTMLButtonElement>(selector)!.click();
  await asentar(m.f);
}
async function noCobrar(m: Montada, cantidad = '1') {
  await pulsar(m, '[data-no-cobrar]');
  escribir(m.el.querySelector('[data-cantidad]'), cantidad);
  const clase = m.el.querySelector('[data-clasificacion]') as HTMLSelectElement;
  clase.value = 'cortesia';
  clase.dispatchEvent(new Event('change'));
  escribir(m.el.querySelector('[data-motivo]'), 'Atención al cliente');
  await asentar(m.f);
}
const enviar = async (m: Montada) => {
  await pulsar(m, '[data-cerrar]');
  return m.ctl.expectOne({ url: `${URL}/cerrar`, method: 'POST' });
};
const DESACTUALIZADO = (total: object | null) => ({
  codigo: 'ven.calculo.desactualizado',
  calculo: total && { totales: total },
});
const ERROR = { status: 422, statusText: 'Regla' };

describe('Cierre técnico (IT-568 B; SPEC-TAL-004 §6.1 puntos 5 y 6; BR-TAL-011, BR-TAL-021)', () => {
  afterEach(() => limpiar());

  it('muestra las cuatro cantidades y los importes del servidor; axe', async () => {
    const m = await montar();
    const l = m.el.querySelector('[data-linea="l-1"]') as HTMLElement;
    expect(l.textContent).toContain('BAL-1 · Balata');
    expect(l.querySelector('[data-autorizada]')!.textContent!.trim()).toBe('3');
    expect(l.querySelector('[data-consumida]')!.textContent!.trim()).toBe('2');
    expect(l.querySelector('[data-a-cobrar]')!.textContent!.trim()).toBe('2');
    expect(l.querySelector('[data-no-cobrada]')!.textContent!.trim()).toBe('0');
    expect(m.el.querySelector('[data-total]')!.textContent).toContain('$1,160.00');
    expect(m.el.querySelector('[data-anticipos]')!.textContent).toContain('Queda saldo');
    expect(botonCerrar(m)!.textContent!.trim()).toBe('Cerrar y generar documento por $1,160.00');
    expect(await violacionesAxe(m.el)).toEqual([]);
    await noCobrar(m);
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('sin tal.importe.consultar no hay ningún importe ni cierre con cobro', async () => {
    const m = await montar({ permisos: ['tal.orden.consultar', 'tal.orden.cerrar'] });
    expect(m.el.textContent).not.toContain('$');
    expect(m.el.querySelector('[data-importe],[data-totales],[data-anticipos]')).toBeNull();
    expect(botonCerrar(m)).toBeNull();
    expect(m.el.querySelector('[data-sin-total]')).not.toBeNull();
  });

  it('sin importes y sin nada que cobrar, cierra con total 0', async () => {
    const m = await montar({
      permisos: ['tal.orden.consultar', 'tal.orden.cerrar'],
      condiciones: {
        ...CONDICIONES,
        documento: undefined,
        anticipos: undefined,
        porPagar: undefined,
        lineas: [linea({ aCobrar: 0, importe: undefined })],
      },
    });
    expect(botonCerrar(m)!.textContent!.trim()).toBe('Cerrar sin cobro');
    const p = await enviar(m);
    expect(p.request.body.totalEsperado).toBe(0);
  });

  it('BR-TAL-011: con pendientes no se cierra y cada condición lleva a lo que falta', async () => {
    const m = await montar({
      condiciones: {
        ...CONDICIONES,
        cumple: false,
        condiciones: [
          { condicion: 'reservas-vivas', cumple: false, lineas: ['l-1'] },
          { condicion: 'calidad-sin-aprobar', cumple: false, ronda: 2 },
          { condicion: 'actividades-abiertas', cumple: false, actividades: ['ac-1'] },
        ],
      },
    });
    expect(botonCerrar(m)!.disabled).toBe(true);
    const c = m.el.querySelector('[data-condiciones]') as HTMLElement;
    expect(c.textContent).toContain('BAL-1 · Balata');
    expect(c.textContent).toContain('La ronda 2 no pasó');
    expect(c.textContent).toContain('Cambiar balatas');
    await pulsar(m, '[data-ir="trabajo"]');
    await pulsar(m, '[data-ir="calidad"]');
    expect(m.destinos).toEqual(['trabajo', 'calidad']);
  });

  it('envía el total mostrado, sin consumos, y enseña el folio y la advertencia', async () => {
    const m = await montar();
    const p = await enviar(m);
    expect(p.request.headers.get('Idempotency-Key')).toBeTruthy();
    expect(p.request.body).toEqual({
      cierreId: expect.any(String),
      consumosNoCobrados: [],
      totalEsperado: 1160,
      version: 14,
    });
    p.flush(CERRADA);
    await asentar(m.f);
    expect(m.versiones).toEqual([15]);
    expect(m.el.querySelector('[data-cerrada]')!.textContent).toContain('V-000009');
    expect(m.el.querySelector('[data-anticipo-devolver]')).not.toBeNull();
    expect(botonCerrar(m)).toBeNull();
  });

  it('BR-TAL-021: la cantidad no cobrada no pasa de lo que se cobra ni admite coma', async () => {
    const m = await montar();
    await noCobrar(m, '2.5');
    await pulsar(m, '[data-cerrar]');
    m.ctl.expectNone(`${URL}/cerrar`);
    expect(m.el.querySelector('[data-error-captura]')!.textContent).toContain('BR-TAL-021');
    escribir(m.el.querySelector('[data-cantidad]'), '1,5');
    await pulsar(m, '[data-cerrar]');
    m.ctl.expectNone(`${URL}/cerrar`);
  });

  it('total cambiado: relee, muestra el del servidor y no reenvía solo', async () => {
    const m = await montar();
    await noCobrar(m);
    expect(botonCerrar(m)!.textContent!.trim()).toBe('Cerrar con lo no cobrado');
    const p = await enviar(m);
    expect(p.request.body.consumosNoCobrados).toEqual([
      { lineaId: 'l-1', cantidad: 1, clasificacion: 'cortesia', motivo: 'Atención al cliente' },
    ]);
    expect(p.request.body.totalEsperado).toBe(1160);
    p.flush(DESACTUALIZADO({ subtotal: 500, impuestos: 80, total: 580 }), ERROR);
    await asentar(m.f);
    await leer(m, CONDICIONES);
    m.ctl.expectNone(`${URL}/cerrar`);
    expect(m.el.querySelector('[data-nuevo-total]')!.textContent).toContain(
      'Revisa el nuevo total',
    );
    expect(m.el.querySelector('[data-total]')!.textContent).toContain('$580.00');
    expect(botonCerrar(m)!.textContent!.trim()).toBe('Cerrar y generar documento por $580.00');
    const otra = await enviar(m);
    expect(otra.request.body.totalEsperado).toBe(580);
    expect(otra.request.body.cierreId).not.toBe(p.request.body.cierreId);
  });

  it('cambiar la captura descarta el total nuevo; sin cálculo queda sin cobro', async () => {
    const m = await montar();
    await noCobrar(m, '2');
    (await enviar(m)).flush(DESACTUALIZADO(null), ERROR);
    await asentar(m.f);
    await leer(m, CONDICIONES);
    expect(botonCerrar(m)!.textContent!.trim()).toBe('Cerrar sin cobro');
    escribir(m.el.querySelector('[data-cantidad]'), '1');
    await asentar(m.f);
    expect(botonCerrar(m)!.textContent!.trim()).toBe('Cerrar con lo no cobrado');
    expect((await enviar(m)).request.body.totalEsperado).toBe(1160);
  });

  it('428: queda esperando autorización y el reenvío lleva la misma captura', async () => {
    const m = await montar();
    await noCobrar(m);
    const p = await enviar(m);
    p.flush(
      {
        tipo: 'requiere-autorizacion',
        solicitudId: 's',
        accion: 'tal.consumo_no_cobrado.autorizar',
      },
      { status: 428, statusText: 'Autorización' },
    );
    await asentar(m.f);
    expect(m.el.querySelector('[data-esperando-autorizacion]')).not.toBeNull();
    expect((await enviar(m)).request.body).toEqual(p.request.body);
  });

  it('respuesta perdida: se repite el mismo cuerpo con el mismo cierreId y la misma clave', async () => {
    const m = await montar();
    const p = await enviar(m);
    const clave = p.request.headers.get('Idempotency-Key');
    p.error(new ProgressEvent('error'), { status: 0 });
    await asentar(m.f);
    expect(botonCerrar(m)!.disabled).toBe(true);
    await pulsar(m, '[data-repetir-envio]');
    const otra = m.ctl.expectOne({ url: `${URL}/cerrar`, method: 'POST' });
    expect(otra.request.body).toEqual(p.request.body);
    expect(otra.request.headers.get('Idempotency-Key')).toBe(clave);
  });

  it('409 de versión: relee y no reenvía', async () => {
    const m = await montar();
    (await enviar(m)).flush(
      { codigo: 'core.version_obsoleta' },
      { status: 409, statusText: 'Conflicto' },
    );
    await asentar(m.f);
    await leer(m, CONDICIONES);
    m.ctl.expectNone(`${URL}/cerrar`);
    expect(m.versiones).toEqual([null]);
  });

  it('sin servidor no se puede cerrar', async () => {
    const m = await montar();
    const p = TestBed.inject(ConexionServicio).verificar();
    m.ctl.expectOne(`${API}/core/salud`).error(new ProgressEvent('error'));
    await p;
    await asentar(m.f);
    expect(botonCerrar(m)!.disabled).toBe(true);
    expect(boton(m.el, 'Actualizar')).toBeDefined();
  });

  it('el documento generado se canceló: reabrir quita el resultado y relee las condiciones (IT-569)', async () => {
    const m = await montar();
    (await enviar(m)).flush(CERRADA);
    await asentar(m.f);
    expect(botonCerrar(m)).toBeNull();
    (m.f.componentInstance as CierreDeLaOrden).reabrir();
    await asentar(m.f);
    await leer(m, CONDICIONES);
    expect(m.el.querySelector('[data-cerrada]')).toBeNull();
    expect(botonCerrar(m)).not.toBeNull();
  });
});
