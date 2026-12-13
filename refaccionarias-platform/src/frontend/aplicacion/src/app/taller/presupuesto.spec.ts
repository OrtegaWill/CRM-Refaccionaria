import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  API,
  asentar,
  boton,
  campoPorEtiqueta,
  conSesion,
  escribir,
  limpiar,
} from '../../pruebas/aplicacion';
import { ORDEN, TAL, configurarTaller, permisosTal } from './ayudas-de-prueba';
import { PresupuestoDeOrden } from './presupuesto';

const BASE = `${TAL}/ordenes/o-1`;
const LINEA = {
  id: 'l-1',
  numero: 1,
  tipo: 'refaccion',
  libre: false,
  conceptoId: 'c-9',
  codigo: 'BAL-1',
  descripcion: 'Balata ficticia',
  unidad: { clave: 'pza', nombre: 'Pieza' },
  cantidades: { presupuestada: 0.3, autorizada: 0, reservada: 0, porSurtir: 0 },
  estado: 'propuesta',
  almacenId: 'a-1',
  existencia: { disponible: 0.1 },
  precioLista: 500,
  precioAplicado: 500,
  descuento: { tipo: 'ninguno', porcentaje: 0, monto: 0 },
  importe: 500,
  tecnicoId: null,
  tiempoEstimadoMin: null,
  hallazgoId: null,
};
const BORRADOR = {
  id: 'p-1',
  version: 1,
  esComplementario: false,
  estado: 'borrador',
  vencido: false,
  vigenteHasta: null,
  moneda: 'MXN',
  subtotal: 500,
  descuentoTotal: 0,
  impuestos: 80,
  total: 580,
  observaciones: null,
  lineas: [LINEA],
  advertencias: [],
  huella: null,
  enviadoEn: null,
  ordenVersion: 1,
};
const resumen = (p: object) => ({ ...p, lineas: undefined });
const TODOS = [
  'tal.orden.consultar',
  'tal.importe.consultar',
  'tal.presupuesto.elaborar',
  'tal.presupuesto.registrar_autorizacion',
];

async function montar(
  versiones: (typeof BORRADOR)[] = [BORRADOR],
  estado = 'enDiagnostico',
  permisos = TODOS,
) {
  const ctl = configurarTaller();
  await conSesion(ctl, permisosTal(...permisos));
  const f = TestBed.createComponent(PresupuestoDeOrden);
  f.componentRef.setInput('orden', { ...ORDEN, estado });
  const avisos: (number | null)[] = [];
  f.componentInstance.cambiada.subscribe((v) => avisos.push(v));
  f.detectChanges();
  await asentar(f);
  ctl.expectOne(`${BASE}/presupuestos`).flush({ elementos: versiones.map(resumen) });
  await asentar(f);
  const ultima = versiones.at(-1);
  if (ultima) {
    ctl.expectOne(`${BASE}/presupuestos/${ultima.version}`).flush(ultima);
    await asentar(f);
  }
  return { f, ctl, el: f.nativeElement as HTMLElement, avisos };
}
const pulsar = async (m: Awaited<ReturnType<typeof montar>>, selector: string) => {
  m.el.querySelector<HTMLButtonElement>(selector)!.click();
  await asentar(m.f);
};

describe('Presupuesto (IT-534; SPEC-TAL-002 §6.1 puntos 4 y 7; AC-TAL-15, AC-TAL-16)', () => {
  afterEach(() => limpiar());

  it('muestra los importes del servidor y el faltante exacto (0.3 - 0.1 = 0.2)', async () => {
    const m = await montar();
    expect(m.el.querySelector('[data-faltante]')!.textContent).toContain('Faltan 0.2');
    expect(m.el.querySelector('[data-total]')!.textContent).toContain('$580.00');
    expect(m.el.textContent).toContain('Presentar al cliente por $580.00');
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('sin presupuesto: crea la versión con cuerpo exacto; complementaria en proceso', async () => {
    const m = await montar([]);
    expect(m.el.textContent).toContain('Todavía no hay presupuesto');
    await pulsar(m, '[data-crear]');
    const r = m.ctl.expectOne(`${BASE}/presupuestos`);
    const cuerpo = r.request.body as Record<string, unknown>;
    expect(cuerpo).toEqual({
      presupuestoId: cuerpo['presupuestoId'],
      esComplementario: false,
      version: 1,
    });
    r.flush({ ...BORRADOR, ordenVersion: 2 }, { status: 201, statusText: 'Created' });
    await asentar(m.f);
    expect(m.avisos).toEqual([2]);
    limpiar();
    TestBed.resetTestingModule();
    const c = await montar([], 'enProceso');
    await pulsar(c, '[data-crear]');
    const q = c.ctl.expectOne(`${BASE}/presupuestos`);
    expect((q.request.body as Record<string, unknown>)['esComplementario']).toBe(true);
  });

  it('agregar línea: busca el concepto, rechaza la coma y manda el cuerpo exacto', async () => {
    const m = await montar();
    await pulsar(m, '[data-agregar-linea]');
    m.ctl.expectOne(`${BASE}/hallazgos`).flush({ elementos: [] });
    escribir(m.el.querySelector('#buscar-concepto'), 'balata');
    await pulsar(m, '[data-buscar-boton]');
    const q = m.ctl.expectOne((x) => x.url === `${API}/cat/conceptos`);
    expect(q.request.params.get('tipo')).toBe('producto');
    expect(q.request.params.get('estado')).toBe('activo');
    expect(q.request.params.get('q')).toBe('balata');
    q.flush({ datos: [{ id: 'c-9', codigo: 'BAL-1', nombre: 'Balata ficticia' }], total: 1 });
    await asentar(m.f);
    await pulsar(m, '[data-resultado="c-9"]');
    escribir(campoPorEtiqueta(m.el, 'Cantidad'), '1,5');
    await asentar(m.f);
    await pulsar(m, '[data-guardar-linea]');
    expect(m.el.textContent).toContain('punto decimal');
    m.ctl.expectNone(`${BASE}/lineas`);
    escribir(campoPorEtiqueta(m.el, 'Cantidad'), '1.5');
    await asentar(m.f);
    await pulsar(m, '[data-guardar-linea]');
    const r = m.ctl.expectOne(`${BASE}/lineas`);
    const cuerpo = r.request.body as Record<string, unknown>;
    expect(cuerpo).toEqual({
      lineaId: cuerpo['lineaId'],
      tipo: 'refaccion',
      conceptoId: 'c-9',
      cantidad: 1.5,
      version: 1,
    });
    r.flush({ ...BORRADOR, ordenVersion: 2 });
    await asentar(m.f);
    expect(m.avisos).toEqual([2]);
    expect(m.el.querySelector('[data-formulario-linea]')).toBeNull();
  });

  it('editar: precarga el descuento manual aunque se aplicó otro y lo reenvía (IT-540)', async () => {
    const linea = {
      ...LINEA,
      descuento: { tipo: 'cliente', porcentaje: 5, monto: 7.5 },
      descuentoManual: 3,
    };
    const m = await montar([{ ...BORRADOR, lineas: [linea] }]);
    await pulsar(m, '[data-editar-linea]');
    m.ctl.expectOne(`${BASE}/hallazgos`).flush({ elementos: [] });
    await pulsar(m, '[data-guardar-linea]');
    const r = m.ctl.expectOne(`${BASE}/lineas/l-1`);
    expect(r.request.body).toEqual({
      lineaId: 'l-1',
      tipo: 'refaccion',
      conceptoId: 'c-9',
      cantidad: 0.3,
      descuentoManual: 3,
      almacenId: 'a-1',
      version: 1,
    });
    r.flush({ ...BORRADOR, ordenVersion: 2 });
    await asentar(m.f);
  });

  it('retirar una línea: DELETE con la versión de la orden', async () => {
    const m = await montar();
    await pulsar(m, '[data-retirar-linea]');
    const r = m.ctl.expectOne(`${BASE}/lineas/l-1?version=1`);
    expect(r.request.method).toBe('DELETE');
    r.flush({ ...BORRADOR, lineas: [], total: 0, ordenVersion: 2 });
    await asentar(m.f);
    expect(m.el.textContent).toContain('Sin líneas');
    expect(m.el.querySelector<HTMLButtonElement>('[data-presentar]')!.disabled).toBe(true);
  });

  it('presentar manda el total visto; si cambió, enseña qué y pide presentar de nuevo', async () => {
    const m = await montar();
    await pulsar(m, '[data-presentar]');
    const r = m.ctl.expectOne(`${BASE}/presupuestos/1/enviar`);
    expect(r.request.body).toEqual({ totalEsperado: 580, version: 1 });
    r.flush(
      {
        codigo: 'tal.presupuesto.desactualizado',
        calculo: { ...BORRADOR, total: 696, lineas: [{ ...LINEA, importe: 600 }] },
      },
      { status: 422, statusText: 'x' },
    );
    await asentar(m.f);
    const aviso = m.el.querySelector('[data-desactualizado]')!.textContent!;
    expect(aviso).toContain('$500.00');
    expect(aviso).toContain('$600.00');
    expect(aviso).toContain('$696.00');
    m.ctl.expectNone(`${BASE}/presupuestos/1/enviar`);
    await pulsar(m, '[data-presentar]');
    const s = m.ctl.expectOne(`${BASE}/presupuestos/1/enviar`);
    expect(s.request.body).toEqual({ totalEsperado: 696, version: 1 });
    expect(s.request.headers.get('Idempotency-Key')).not.toBe(
      r.request.headers.get('Idempotency-Key'),
    );
  });

  it('respuesta perdida al presentar: se repite igual y nada más se puede escribir', async () => {
    const m = await montar();
    await pulsar(m, '[data-presentar]');
    const primero = m.ctl.expectOne(`${BASE}/presupuestos/1/enviar`);
    primero.error(new ProgressEvent('error'));
    await asentar(m.f);
    expect(m.f.componentInstance.porConfirmar()).toBe(true);
    expect(m.el.querySelector<HTMLButtonElement>('[data-presentar]')!.disabled).toBe(true);
    expect(m.el.querySelector<HTMLButtonElement>('[data-retirar-linea]')!.disabled).toBe(true);
    await pulsar(m, '[data-repetir-envio]');
    const segundo = m.ctl.expectOne(`${BASE}/presupuestos/1/enviar`);
    expect(segundo.request.headers.get('Idempotency-Key')).toBe(
      primero.request.headers.get('Idempotency-Key'),
    );
    expect(segundo.request.body).toEqual(primero.request.body);
    segundo.flush({ ...BORRADOR, estado: 'enviado', ordenVersion: 2 });
    await asentar(m.f);
    m.ctl.expectOne(`${BASE}/presupuestos`).flush({ elementos: [resumen(BORRADOR)] });
    await asentar(m.f);
    m.ctl.expectOne(`${BASE}/presupuestos/1`).flush({ ...BORRADOR, estado: 'enviado' });
    await asentar(m.f);
    expect(m.f.componentInstance.porConfirmar()).toBe(false);
    expect(boton(m.el, 'Autorización del cliente')).not.toBeNull();
  });

  it('409 de versión obsoleta: se vuelve a leer y no se reenvía', async () => {
    const m = await montar();
    await pulsar(m, '[data-retirar-linea]');
    m.ctl
      .expectOne(`${BASE}/lineas/l-1?version=1`)
      .flush({ codigo: 'core.version_obsoleta' }, { status: 409, statusText: 'x' });
    await asentar(m.f);
    expect(m.avisos).toEqual([null]);
    m.ctl.expectOne(`${BASE}/presupuestos`).flush({ elementos: [resumen(BORRADOR)] });
    await asentar(m.f);
    m.ctl.expectOne(`${BASE}/presupuestos/1`).flush(BORRADOR);
    await asentar(m.f);
    m.ctl.expectNone(`${BASE}/lineas/l-1?version=1`);
  });

  it('vencido: se avisa y no se puede autorizar; el principal enviado no se descarta', async () => {
    const m = await montar([{ ...BORRADOR, estado: 'enviado', vencido: true }], 'presupuestada');
    expect(m.el.querySelector('[data-aviso-vencido]')).not.toBeNull();
    expect(boton(m.el, 'Autorización del cliente')).toBeNull();
    expect(boton(m.el, 'Descartar versión')).toBeNull();
    expect(boton(m.el, 'Nueva versión')).not.toBeNull();
    expect(boton(m.el, 'Imprimir')).not.toBeNull();
  });

  it('sin permiso de elaborar ni de registrar, solo consulta', async () => {
    const m = await montar([BORRADOR], 'enDiagnostico', [
      'tal.orden.consultar',
      'tal.importe.consultar',
    ]);
    expect(m.el.querySelector('[data-agregar-linea]')).toBeNull();
    expect(m.el.querySelector('[data-presentar]')).toBeNull();
    expect(m.el.querySelector('[data-crear]')).toBeNull();
    expect(boton(m.el, 'Imprimir')).not.toBeNull();
  });
});
