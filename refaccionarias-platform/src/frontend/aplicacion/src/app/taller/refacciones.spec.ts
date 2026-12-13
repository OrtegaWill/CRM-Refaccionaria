import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import { API, asentar, conSesion, escribir, limpiar } from '../../pruebas/aplicacion';
import { ORDEN, TAL, configurarTaller, permisosTal } from './ayudas-de-prueba';
import { RefaccionesDeOrden } from './refacciones';

const BASE = `${TAL}/ordenes/o-1`;
const LINEA = {
  id: 'l-1',
  numero: 1,
  tipo: 'refaccion',
  codigo: 'BAL-1',
  descripcion: 'Balata ficticia',
  unidad: { clave: 'pza', nombre: 'Pieza' },
  cantidades: {
    presupuestada: 4,
    autorizada: 4,
    consumida: 1,
    noRequerida: 0,
    cobrada: 0,
    reservada: 2,
    porSurtir: 1,
  },
  estado: 'autorizada',
  precioAplicado: 500,
  importe: 2000,
};
const VERSIONES = { elementos: [{ id: 'p-1', version: 1, estado: 'autorizado' }] };
const DETALLE = { id: 'p-1', version: 1, lineas: [LINEA] };
const PENDIENTE = {
  lineaId: 'l-7',
  codigo: 'SUS-7',
  descripcion: 'Sustituta ficticia',
  unidadMedida: 'Pieza',
  autorizada: 1,
  consumida: 0,
  noRequerida: 0,
  reservada: 1,
  porSurtir: 0,
};
const TODOS = [
  'tal.orden.consultar',
  'tal.importe.consultar',
  'tal.presupuesto.elaborar',
  'tal.refaccion.solicitar',
  'tal.refaccion.devolver',
];
const ORDEN_AUTORIZADA = { ...ORDEN, estado: 'autorizada', version: 5 };

async function montar(permisos = TODOS, orden: object = ORDEN_AUTORIZADA) {
  const ctl = configurarTaller();
  await conSesion(ctl, permisosTal(...permisos));
  const f = TestBed.createComponent(RefaccionesDeOrden);
  f.componentRef.setInput('orden', orden);
  const avisos: (number | null)[] = [];
  f.componentInstance.cambiada.subscribe((v) => avisos.push(v));
  f.detectChanges();
  await asentar(f);
  const m = { f, ctl, el: f.nativeElement as HTMLElement, avisos };
  if (permisos.includes('tal.importe.consultar')) await responderLineas(m);
  return m;
}
async function responderLineas(m: {
  f: Awaited<ReturnType<typeof montar>>['f'];
  ctl: Awaited<ReturnType<typeof montar>>['ctl'];
}) {
  m.ctl.expectOne(`${BASE}/presupuestos`).flush(VERSIONES);
  await asentar(m.f);
  m.ctl.expectOne(`${BASE}/presupuestos/1`).flush(DETALLE);
  await asentar(m.f);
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

describe('Refacciones de la orden (IT-552; OC-24, SPEC-TAL-003 §6.1 punto 11)', () => {
  afterEach(() => limpiar());

  it('cantidades por línea, sin un solo importe', async () => {
    const m = await montar();
    const texto = m.el.querySelector('[data-cantidades]')!.textContent!.replace(/\s+/g, ' ');
    expect(texto).toContain('Presupuestada 4 · autorizada 4 · entregada 1 · pendiente 3 Pieza');
    expect(texto).toContain('faltan 1 por apartar');
    expect(m.el.textContent).not.toContain('$');
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('sin tal.importe.consultar no pide presupuestos; el almacén ve sus pendientes', async () => {
    const m = await montar(['tal.orden.consultar', 'tal.refaccion.entregar']);
    m.ctl.expectNone(`${BASE}/presupuestos`);
    const r = m.ctl.expectOne((x) => x.url === `${TAL}/surtido-pendiente`);
    expect(r.request.params.get('ordenId')).toBe('o-1');
    r.flush({ datos: [PENDIENTE], total: 1 });
    await asentar(m.f);
    expect(m.el.textContent).toContain('Sustituta ficticia');
    expect(m.el.textContent).not.toContain('$');
  });

  it('sin ninguna consulta disponible lo dice y no pide nada', async () => {
    const m = await montar(['tal.orden.consultar', 'tal.refaccion.solicitar']);
    expect(m.el.querySelector('[data-sin-fuente]')).not.toBeNull();
    m.ctl.expectNone((x) => x.url.startsWith(TAL));
  });

  it('solicitar y completar reservas: cuerpos exactos y la versión nueva sube', async () => {
    const m = await montar();
    await pulsar(m, '[data-solicitar]');
    const r = m.ctl.expectOne(`${BASE}/solicitudes-surtido`);
    expect(r.request.body).toEqual({ lineas: ['l-1'] });
    r.flush({ lineas: [], estadoOrden: 'autorizada', version: 6 });
    await asentar(m.f);
    await responderLineas(m);
    expect(m.avisos).toEqual([6]);
    await pulsar(m, '[data-completar]');
    const c = m.ctl.expectOne(`${BASE}/completar-reservas`);
    expect(c.request.body).toBeNull();
    c.flush({ lineas: [], estadoOrden: 'autorizada', version: 7 });
    await asentar(m.f);
    await responderLineas(m);
  });

  it('ajustar lo requerido: tope, cuerpo exacto y conflicto de versión vuelve a leer', async () => {
    const m = await montar();
    await pulsar(m, '[data-ajustar]');
    await poner(m, '[data-cantidad]', '3.5');
    await poner(m, '[data-motivo]', 'Ya no hace falta');
    await pulsar(m, '[data-confirmar-ajuste]');
    expect(m.el.querySelector('[data-error-captura]')!.textContent).toContain('3');
    await poner(m, '[data-cantidad]', '2');
    await pulsar(m, '[data-confirmar-ajuste]');
    const r = m.ctl.expectOne(`${BASE}/lineas/l-1/ajustar-requerido`);
    expect(r.request.body).toEqual({
      cantidadNoRequerida: 2,
      motivo: 'Ya no hace falta',
      version: 5,
    });
    r.flush({ codigo: 'core.version_obsoleta' }, { status: 409, statusText: 'x' });
    await asentar(m.f);
    await responderLineas(m);
    expect(m.avisos).toEqual([null]);
    expect(m.el.querySelector('[data-formulario-ajuste]')).toBeNull();
  });

  it('sustituir: cuerpo exacto; sin permiso de importes no se enseña el precio', async () => {
    const permisos = ['tal.orden.consultar', 'tal.presupuesto.elaborar', 'tal.refaccion.entregar'];
    const m = await montar(permisos);
    const pendientes = () => m.ctl.expectOne((x) => x.url === `${TAL}/surtido-pendiente`);
    pendientes().flush({ datos: [{ ...PENDIENTE, lineaId: 'l-1' }], total: 1 });
    await asentar(m.f);
    await pulsar(m, '[data-sustituir]');
    await poner(m, '[data-buscar-concepto]', 'balata');
    await pulsar(m, '[data-buscar-boton]');
    m.ctl
      .expectOne((x) => x.url === `${API}/cat/conceptos`)
      .flush({ datos: [{ id: 'c-2', codigo: 'BAL-2', nombre: 'Otra balata' }], total: 1 });
    await asentar(m.f);
    await pulsar(m, '[data-resultado="c-2"]');
    await poner(m, '[data-motivo]', 'No había');
    await pulsar(m, '[data-confirmar-sustitucion]');
    const r = m.ctl.expectOne(`${BASE}/lineas/l-1/sustituir`);
    const cuerpo = r.request.body as Record<string, unknown>;
    expect(cuerpo).toEqual({
      sustitucionId: cuerpo['sustitucionId'],
      lineaNuevaId: cuerpo['lineaNuevaId'],
      conceptoId: 'c-2',
      cantidad: 1,
      motivo: 'No había',
      version: 5,
    });
    r.flush(
      {
        heredaAutorizacion: false,
        lineaNueva: { id: 'l-9', importe: 999, precioAplicado: 999 },
        version: 6,
      },
      { status: 201, statusText: 'Created' },
    );
    await asentar(m.f);
    pendientes().flush({ datos: [], total: 0 });
    await asentar(m.f);
    expect(m.el.querySelector('[data-hecho]')!.textContent).toContain('propuesta');
    expect(m.el.textContent).not.toContain('999');
    expect(m.el.textContent).not.toContain('$');
  });

  it('fuera de los estados de surtido no hay acciones', async () => {
    const m = await montar(TODOS, { ...ORDEN_AUTORIZADA, estado: 'terminada' });
    expect(m.el.querySelector('[data-solicitar], [data-ajustar], [data-devolver]')).toBeNull();
  });
});
