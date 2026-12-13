import { TestBed } from '@angular/core/testing';
import { ConexionServicio } from '@nucleo/conexion/conexion.servicio';
import { violacionesAxe } from '@ui/pruebas/axe';
import { API, asentar, conSesion, escribir, limpiar } from '../../pruebas/aplicacion';
import { ORDEN, TAL, configurarTaller, permisosTal } from './ayudas-de-prueba';
import { ComplementarioDeLaOrden } from './complementario';

const URL = `${TAL}/ordenes/o-1`;
const ENTREGA = {
  ...ORDEN,
  estado: 'listaEntrega',
  acciones: ['cobroComplementario'],
  version: 15,
};
const PERMISOS = ['tal.orden.consultar', 'tal.orden.cerrar', 'tal.importe.consultar'];
const linea = (extra = {}) => ({
  lineaId: 'l-1',
  tipo: 'refaccion',
  estado: 'realizada',
  autorizada: 3,
  consumida: 3,
  aCobrar: 1,
  noCobrada: 2,
  ...extra,
});
const CONDICIONES = { cumple: true, condiciones: [], lineas: [linea()], version: 15 };
const NOMBRES = {
  elementos: [{ lineaId: 'l-1', codigo: 'BAL-1', descripcion: 'Balata', estado: 'realizada' }],
};
const total = (t: number) => ({
  codigo: 'ven.calculo.desactualizado',
  calculo: { totales: { subtotal: t, impuestos: 0, total: t } },
});
const ERROR = { status: 422, statusText: 'Regla' };

async function montar(o: { condiciones?: object; permisos?: string[] } = {}) {
  const ctl = configurarTaller();
  await conSesion(ctl, permisosTal(...(o.permisos ?? PERMISOS)));
  const f = TestBed.createComponent(ComplementarioDeLaOrden);
  f.componentRef.setInput('orden', ENTREGA);
  const versiones: (number | null)[] = [];
  f.componentInstance.cambiada.subscribe((v) => versiones.push(v));
  f.detectChanges();
  await asentar(f);
  const m = { f, ctl, el: f.nativeElement as HTMLElement, versiones };
  await leer(m, o.condiciones ?? CONDICIONES);
  return m;
}
type Montada = Awaited<ReturnType<typeof montar>>;

async function leer(m: Pick<Montada, 'f' | 'ctl'>, condiciones: object) {
  m.ctl.expectOne(`${URL}/condiciones-cierre`).flush(condiciones);
  await asentar(m.f);
  m.ctl.expectOne(`${URL}/lineas`).flush(NOMBRES);
  await asentar(m.f);
}
const boton = (m: Montada, s: string) => m.el.querySelector<HTMLButtonElement>(s);
async function cantidad(m: Montada, valor: string) {
  escribir(m.el.querySelector('[data-cantidad]'), valor);
  await asentar(m.f);
}
async function enviar(m: Montada, selector: '[data-calcular]' | '[data-cobrar]') {
  boton(m, selector)!.click();
  await asentar(m.f);
  return m.ctl.expectOne({ url: `${URL}/cobro-complementario`, method: 'POST' });
}
async function conTotal(m: Montada, t = 580) {
  await cantidad(m, '2');
  (await enviar(m, '[data-calcular]')).flush(total(t), ERROR);
  await asentar(m.f);
}

describe('Cobro complementario (IT-568 C; SPEC-TAL-004 §6.1 punto 6; DEC-266; BR-TAL-021)', () => {
  afterEach(() => limpiar());

  it('solo lo consumido y no cobrado, sin importes antes de que los mande el servidor; axe', async () => {
    const m = await montar({
      condiciones: {
        ...CONDICIONES,
        lineas: [
          linea(),
          linea({ lineaId: 'l-2', noCobrada: 0 }),
          linea({ lineaId: 'l-3', tipo: 'manoObra' }),
        ],
      },
    });
    expect(m.el.querySelectorAll('[data-linea]').length).toBe(1);
    expect(m.el.textContent).toContain('BAL-1 · Balata');
    expect(m.el.textContent).toContain('hasta 2');
    expect(m.el.textContent).not.toContain('$');
    expect(boton(m, '[data-cobrar]')).toBeNull();
    expect(await violacionesAxe(m.el)).toEqual([]);
    await conTotal(m);
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('no se pide más de lo no cobrado ni con coma', async () => {
    const m = await montar();
    for (const malo of ['', '2.5', '1,5', '0']) {
      await cantidad(m, malo);
      boton(m, '[data-calcular]')!.click();
      await asentar(m.f);
      m.ctl.expectNone(`${URL}/cobro-complementario`);
      expect(m.el.querySelector('[data-error-captura]')).not.toBeNull();
    }
  });

  it('pide el total con 0 y cobra exactamente el que mandó el servidor', async () => {
    const m = await montar();
    await cantidad(m, '2');
    const calculo = await enviar(m, '[data-calcular]');
    expect(calculo.request.body).toEqual({
      cierreId: expect.any(String),
      lineas: [{ lineaId: 'l-1', cantidad: 2 }],
      totalEsperado: 0,
      version: 15,
    });
    calculo.flush(total(580), ERROR);
    await asentar(m.f);
    m.ctl.expectNone(`${URL}/cobro-complementario`);
    expect(m.el.querySelector('[data-nuevo-total]')).toBeNull();
    expect(boton(m, '[data-cobrar]')!.textContent!.trim()).toBe('Cobrar $580.00');
    const p = await enviar(m, '[data-cobrar]');
    expect(p.request.headers.get('Idempotency-Key')).toBeTruthy();
    expect(p.request.body).toEqual({ ...calculo.request.body, totalEsperado: 580 });
    p.flush({
      cierreId: 'x',
      estado: 'listaEntrega',
      documento: { id: 'd-2', folio: 'V-000010', total: 580, saldoPorPagar: 580 },
      lineas: [],
      advertencias: ['tal.cierre.anticipo_por_devolver'],
      version: 16,
    });
    await asentar(m.f);
    expect(m.versiones).toEqual([16]);
    expect(m.el.querySelector('[data-generado]')!.textContent).toContain('V-000010');
    expect(m.el.querySelector('[data-anticipo-devolver]')).not.toBeNull();
    expect(boton(m, '[data-cobrar]')).toBeNull();
  });

  it('sin importe (DEC-265): lo dice, sin «Cobrar» ni reintento, hasta cambiar la captura', async () => {
    const m = await montar();
    await cantidad(m, '2');
    (await enviar(m, '[data-calcular]')).flush(
      { codigo: 'tal.cobro_complementario.sin_importe' },
      ERROR,
    );
    await asentar(m.f);
    m.ctl.expectNone(`${URL}/cobro-complementario`);
    expect(m.el.querySelector('[data-error-complementario]')!.textContent).toContain(
      'no hay nada que cobrar',
    );
    expect(m.el.querySelector('[data-cobrar],[data-calcular],[data-repetir-envio]')).toBeNull();
    await cantidad(m, '1');
    expect(m.el.querySelector('[data-error-complementario]')).toBeNull();
    expect(boton(m, '[data-calcular]')).not.toBeNull();
  });

  it('total cambiado al cobrar: lo enseña y no reenvía solo; cambiar la captura lo descarta', async () => {
    const m = await montar();
    await conTotal(m);
    (await enviar(m, '[data-cobrar]')).flush(total(600), ERROR);
    await asentar(m.f);
    m.ctl.expectNone(`${URL}/cobro-complementario`);
    expect(m.el.querySelector('[data-nuevo-total]')).not.toBeNull();
    expect(boton(m, '[data-cobrar]')!.textContent!.trim()).toBe('Cobrar $600.00');
    await cantidad(m, '1');
    expect(boton(m, '[data-cobrar]')).toBeNull();
    expect(boton(m, '[data-calcular]')).not.toBeNull();
  });

  it('428: queda esperando y el reenvío lleva la misma captura', async () => {
    const m = await montar();
    await conTotal(m);
    const p = await enviar(m, '[data-cobrar]');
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
    expect((await enviar(m, '[data-cobrar]')).request.body).toEqual(p.request.body);
  });

  it('respuesta perdida: se repite el mismo cuerpo, cierreId y clave', async () => {
    const m = await montar();
    await conTotal(m);
    const p = await enviar(m, '[data-cobrar]');
    p.error(new ProgressEvent('error'), { status: 0 });
    await asentar(m.f);
    expect(boton(m, '[data-cobrar]')!.disabled).toBe(true);
    boton(m, '[data-repetir-envio]')!.click();
    await asentar(m.f);
    const otra = m.ctl.expectOne({ url: `${URL}/cobro-complementario`, method: 'POST' });
    expect(otra.request.body).toEqual(p.request.body);
    expect(otra.request.headers.get('Idempotency-Key')).toBe(
      p.request.headers.get('Idempotency-Key'),
    );
  });

  it('409 de versión: relee, conserva el aviso y no reenvía', async () => {
    const m = await montar();
    await conTotal(m);
    (await enviar(m, '[data-cobrar]')).flush(
      { codigo: 'core.version_obsoleta' },
      { status: 409, statusText: 'Conflicto' },
    );
    await asentar(m.f);
    await leer(m, CONDICIONES);
    m.ctl.expectNone(`${URL}/cobro-complementario`);
    expect(m.el.querySelector('[data-error-complementario]')).not.toBeNull();
    expect(m.versiones).toEqual([null]);
    expect(boton(m, '[data-cobrar]')).toBeNull();
  });

  it('sin tal.importe.consultar no hay importes ni cobro', async () => {
    const m = await montar({ permisos: ['tal.orden.consultar', 'tal.orden.cerrar'] });
    expect(m.el.querySelector('[data-calcular],[data-cobrar],input')).toBeNull();
    expect(m.el.querySelector('[data-sin-total]')).not.toBeNull();
  });

  it('sin nada pendiente lo dice; sin servidor no se envía', async () => {
    const nada = await montar({
      condiciones: { ...CONDICIONES, lineas: [linea({ noCobrada: 0 })] },
    });
    expect(nada.el.querySelector('[data-sin-consumo]')).not.toBeNull();
    limpiar();
    TestBed.resetTestingModule();
    const m = await montar();
    const p = TestBed.inject(ConexionServicio).verificar();
    m.ctl.expectOne(`${API}/core/salud`).error(new ProgressEvent('error'));
    await p;
    await asentar(m.f);
    expect(boton(m, '[data-calcular]')!.disabled).toBe(true);
  });
});
