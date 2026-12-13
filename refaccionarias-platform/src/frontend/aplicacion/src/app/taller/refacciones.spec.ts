import { ComponentFixture, TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import { API, asentar, conSesion, escribir, limpiar } from '../../pruebas/aplicacion';
import { ORDEN, TAL, configurarTaller, permisosTal } from './ayudas-de-prueba';
import { RefaccionesDeOrden } from './refacciones';

const BASE = `${TAL}/ordenes/o-1`;
const LINEA = {
  lineaId: 'l-1',
  numero: 1,
  tipo: 'refaccion',
  codigo: 'BAL-1',
  descripcion: 'Balata ficticia',
  unidadMedida: 'Pieza',
  almacenId: null,
  estado: 'autorizada',
  presupuestada: 4,
  autorizada: 4,
  reservada: 2,
  porSurtir: 1,
  entregada: 1,
  consumida: 1,
  devuelta: 0,
  noRequerida: 0,
  cobrada: 0,
  sustituyeAId: null,
  sustitutas: [],
};
const TODOS = [
  'tal.orden.consultar',
  'tal.importe.consultar',
  'tal.presupuesto.elaborar',
  'tal.refaccion.solicitar',
  'tal.refaccion.devolver',
];
const ORDEN_AUTORIZADA = { ...ORDEN, estado: 'autorizada', version: 5 };

async function montar(
  permisos = TODOS,
  orden: object = ORDEN_AUTORIZADA,
  lineas: readonly object[] = [LINEA],
) {
  const ctl = configurarTaller();
  await conSesion(ctl, permisosTal(...permisos));
  const f = TestBed.createComponent(RefaccionesDeOrden);
  f.componentRef.setInput('orden', orden);
  const avisos: (number | null)[] = [];
  f.componentInstance.cambiada.subscribe((v) => avisos.push(v));
  f.detectChanges();
  await asentar(f);
  const m = { f, ctl, el: f.nativeElement as HTMLElement, avisos };
  await responderLineas(m, lineas);
  return m;
}
async function responderLineas(
  m: {
    f: ComponentFixture<RefaccionesDeOrden>;
    ctl: ReturnType<typeof configurarTaller>;
  },
  elementos: readonly object[] = [LINEA],
) {
  m.ctl.expectOne(`${BASE}/lineas`).flush({ elementos });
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
    expect(texto).toContain(
      'Presupuestada 4 · autorizada 4 · entregada 1 · devuelta 0 · pendiente 3 Pieza',
    );
    expect(texto).toContain('faltan 1 por apartar');
    expect(m.el.textContent).not.toContain('$');
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('el almacenista, sin importes, ve y devuelve la línea surtida completa, y ve la sustituta', async () => {
    const surtida = {
      ...LINEA,
      autorizada: 3,
      entregada: 3,
      consumida: 2,
      devuelta: 1,
      noRequerida: 1,
      cobrada: 2,
      reservada: 0,
      porSurtir: 0,
    };
    const sustituta = {
      ...LINEA,
      lineaId: 'l-9',
      descripcion: 'Sustituta ficticia',
      entregada: 0,
      consumida: 0,
      sustituyeAId: 'l-2',
    };
    const m = await montar(['tal.orden.consultar', 'tal.refaccion.devolver'], ORDEN_AUTORIZADA, [
      surtida,
      sustituta,
      { ...LINEA, lineaId: 'l-3', tipo: 'manoObra', descripcion: 'Mano de obra ficticia' },
      { ...LINEA, lineaId: 'l-4', estado: 'propuesta', descripcion: 'Propuesta ficticia' },
    ]);
    m.ctl.expectNone((x) => x.url.includes('presupuestos') || x.url.includes('surtido-pendiente'));
    const fila = m.el.querySelector('[data-refaccion="l-1"]')!;
    expect(fila.textContent!.replace(/\s+/g, ' ')).toContain(
      'entregada 3 · devuelta 1 · pendiente 0',
    );
    expect(fila.textContent).toContain('cobrada 2');
    expect(fila.querySelector('[data-devolver]')).not.toBeNull();
    expect(m.el.querySelector('[data-refaccion="l-9"]')!.textContent).toContain('Sustituta');
    expect(m.el.querySelectorAll('[data-refaccion]')).toHaveLength(2);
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
    const m = await montar(['tal.orden.consultar', 'tal.presupuesto.elaborar']);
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
      cantidad: 3,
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
    await responderLineas(m, []);
    expect(m.el.querySelector('[data-hecho]')!.textContent).toContain('propuesta');
    expect(m.el.textContent).not.toContain('999');
    expect(m.el.textContent).not.toContain('$');
  });

  it('fuera de los estados de surtido no hay acciones', async () => {
    const m = await montar(TODOS, { ...ORDEN_AUTORIZADA, estado: 'terminada' });
    expect(m.el.querySelector('[data-solicitar], [data-ajustar], [data-devolver]')).toBeNull();
  });
});
