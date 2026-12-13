import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import { asentar, conSesion, escribir, limpiar } from '../../pruebas/aplicacion';
import { AsignacionDeLaOrden } from './asignacion';
import { ORDEN, TAL, configurarTaller, permisosTal } from './ayudas-de-prueba';

// IT-555 (OC-25; SPEC-TAL-003 §6.1 puntos 4 y 11): asignación desde la ficha.
const BASE = `${TAL}/ordenes/o-1`;
const ORDEN_AUTORIZADA = {
  ...ORDEN,
  estado: 'autorizada',
  version: 7,
  unidad: { ...ORDEN.unidad, tipoUnidadId: 't-camion' },
};
const TECNICO = {
  id: 'te-1',
  usuario: { id: 'u-9', nombre: 'Técnico Ficticio' },
  especialidades: null,
  activo: true,
  version: 1,
};
const BAHIA = {
  id: 'b-1',
  codigo: 'B1',
  nombre: 'Fosa ficticia',
  tiposUnidad: ['t-auto'],
  activa: true,
  ocupadaPor: [{ ordenId: 'o-8', folio: 'S-000008' }],
  version: 1,
};
const LINEA = {
  lineaId: 'l-1',
  numero: 1,
  tipo: 'manoObra',
  codigo: 'MO-1',
  descripcion: 'Mano de obra ficticia',
  estado: 'autorizada',
};
const pag = (datos: object[]) => ({ datos, total: datos.length, pagina: 1, tamano: 200 });

async function contestar(
  m: { ctl: ReturnType<typeof configurarTaller>; f: Parameters<typeof asentar>[0] },
  actividades: object[] = [],
  asignaciones: object[] = [],
) {
  const de = (u: string) => m.ctl.expectOne((x) => x.url === u && x.method === 'GET');
  de(`${BASE}/asignaciones`).flush(pag(asignaciones));
  de(`${TAL}/tecnicos`).flush(pag([TECNICO]));
  de(`${TAL}/bahias`).flush(pag([BAHIA]));
  de(`${BASE}/actividades`).flush({ elementos: actividades });
  de(`${BASE}/lineas`).flush({ elementos: [LINEA] });
  await asentar(m.f);
}

async function montar(asignaciones: object[] = []) {
  const ctl = configurarTaller();
  await conSesion(ctl, permisosTal('tal.asignacion.administrar', 'tal.actividad.registrar'));
  const f = TestBed.createComponent(AsignacionDeLaOrden);
  f.componentRef.setInput('orden', ORDEN_AUTORIZADA);
  f.detectChanges();
  const m = { f, ctl, el: f.nativeElement as HTMLElement };
  await contestar(m, [], asignaciones);
  return m;
}
type Montado = Awaited<ReturnType<typeof montar>>;
const elegir = async (m: Montado, selector: string, valor: string) => {
  const campo = m.el.querySelector<HTMLSelectElement>(selector)!;
  campo.value = valor;
  campo.dispatchEvent(new Event('change'));
  await asentar(m.f);
};
const pulsar = async (m: Montado, selector: string) => {
  m.el.querySelector<HTMLButtonElement>(selector)!.click();
  await asentar(m.f);
};

describe('Asignación de la orden (IT-555; OC-25, SPEC-TAL-003 §6.1 punto 11)', () => {
  afterEach(() => limpiar());

  it('la bahía ocupada o de otro tipo avisa y no impide guardar; cuerpo exacto y advertencias', async () => {
    const m = await montar();
    await elegir(m, '[data-tecnico]', 'te-1');
    await elegir(m, '[data-bahia]', 'b-1');
    const avisos = m.el.querySelectorAll('[data-aviso-bahia]');
    expect(avisos.length).toBe(2);
    expect(avisos[0].textContent).toContain('S-000008');
    expect(m.el.querySelector<HTMLButtonElement>('[data-guardar]')!.disabled).toBe(false);
    expect(await violacionesAxe(m.el)).toEqual([]);
    await pulsar(m, '[data-guardar]');
    const r = m.ctl.expectOne((x) => x.url === `${BASE}/asignaciones` && x.method === 'POST');
    const cuerpo = r.request.body as Record<string, unknown>;
    expect(cuerpo).toEqual({
      asignacionId: cuerpo['asignacionId'],
      papel: 'responsable',
      tecnicoId: 'te-1',
      bahiaId: 'b-1',
      version: 7,
    });
    r.flush(
      {
        asignacion: {},
        estadoOrden: 'autorizada',
        advertencias: [{ codigo: 'tal.bahia.ocupada', mensaje: 'La bahía ya tiene otra orden.' }],
        version: 8,
      },
      { status: 201, statusText: 'Created' },
    );
    await asentar(m.f);
    await contestar(m);
    expect(m.el.querySelector('[data-advertencia]')!.textContent).toContain('otra orden');
  });

  it('propone la actividad de la mano de obra; sin respuesta se repite con el mismo actividadId', async () => {
    const m = await montar();
    expect(m.el.querySelector('[data-propuesta="l-1"]')!.textContent).toContain(
      'Mano de obra ficticia',
    );
    await elegir(m, '[data-tecnico-actividad]', 'te-1');
    escribir(m.el.querySelector('[data-estimado]'), '45');
    await asentar(m.f);
    await pulsar(m, '[data-crear-actividad]');
    const es = (x: { url: string; method: string }) =>
      x.url === `${BASE}/actividades` && x.method === 'POST';
    const primero = m.ctl.expectOne(es);
    const cuerpo = primero.request.body as Record<string, unknown>;
    expect(cuerpo).toEqual({
      actividadId: cuerpo['actividadId'],
      clase: 'trabajo',
      lineaId: 'l-1',
      descripcion: 'Mano de obra ficticia',
      tecnicoId: 'te-1',
      tiempoEstimadoMin: 45,
    });
    primero.flush(null, { status: 503, statusText: 'x' });
    await asentar(m.f);
    // Sin respuesta no se cierra: cerrar perdería la clave y el actividadId, y reabrir podría duplicar.
    let cerrado = 0;
    m.f.componentInstance.cerrar.subscribe(() => cerrado++);
    expect(m.el.querySelector<HTMLButtonElement>('[data-cerrar-asignacion]')!.disabled).toBe(true);
    await pulsar(m, '[data-cerrar-asignacion]');
    expect(cerrado).toBe(0);
    await pulsar(m, '[data-repetir-envio]');
    const segundo = m.ctl.expectOne(es);
    expect(segundo.request.body).toEqual(cuerpo);
    expect(segundo.request.headers.get('Idempotency-Key')).toBe(
      primero.request.headers.get('Idempotency-Key'),
    );
    segundo.flush(
      { actividad: {}, estadoOrden: 'autorizada', version: 8 },
      { status: 201, statusText: 'Created' },
    );
    await asentar(m.f);
    await contestar(m, [
      {
        id: 'a-1',
        lineaId: 'l-1',
        estado: 'pendiente',
        descripcion: 'x',
        tecnico: TECNICO.usuario,
      },
    ]);
    expect(m.el.querySelector('[data-propuesta]')).toBeNull();
  });

  it('retirar a un apoyo pide el motivo y manda el cuerpo exacto', async () => {
    const apoyo = {
      id: 'as-2',
      ordenId: 'o-1',
      papel: 'apoyo',
      tecnico: TECNICO.usuario,
      bahiaId: null,
      desde: '2026-12-06T10:00:00Z',
      hasta: null,
    };
    const m = await montar([apoyo]);
    await pulsar(m, '[data-retirar]');
    await pulsar(m, '[data-confirmar-retiro]');
    expect(m.el.querySelector('[data-error-captura]')!.textContent).toContain('por qué se retira');
    m.ctl.expectNone((x) => x.method === 'POST');
    escribir(m.el.querySelector('[data-motivo-retiro]'), 'Terminó su parte');
    await asentar(m.f);
    await pulsar(m, '[data-confirmar-retiro]');
    const r = m.ctl.expectOne(`${BASE}/asignaciones/as-2/retirar`);
    expect(r.request.body).toEqual({ motivo: 'Terminó su parte' });
    expect(r.request.headers.get('Idempotency-Key')).toBeTruthy();
    r.flush(apoyo);
    await asentar(m.f);
    await contestar(m);
    expect(m.el.querySelector('[data-hecho]')!.textContent).toContain('Apoyo retirado');
  });
});
