import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  asentar,
  boton,
  conSesion,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { CRM, REGISTRAR, TODAS, configurarCrm, permisosCrm } from './ayudas-de-prueba';
import { EmbudoDeOportunidades } from './embudo';

// IT-439 (PC2; SPEC-CRM-002 §6 punto 5; AC-CRM-06). Literales copiados de `Embudo.cs` (no de los tipos de la
// aplicación, L4). Datos ficticios.
const ADMINISTRAR = 'crm.oportunidad.administrar';
const ETAPAS_ADMIN = 'crm.etapa.administrar';
const EMBUDO = `${CRM}/embudo`;
const ROTULO =
  'Estimación: monto estimado de cada oportunidad por su probabilidad. No es un ingreso comprometido.';
const RESPUESTA = {
  etapas: [
    {
      etapa: { id: 'e-1', nombre: 'Contacto', tipo: 'abierta' },
      orden: 1,
      totales: [
        { moneda: 'MXN', oportunidades: 3, montoEstimado: 1000, ponderado: 250.5 },
        { moneda: 'USD', oportunidades: 1, montoEstimado: 400, ponderado: 100.1234 },
      ],
    },
    { etapa: { id: 'e-2', nombre: 'Cotizada', tipo: 'abierta' }, orden: 2, totales: [] },
  ],
  rotuloDelPonderado: ROTULO,
};

async function montar(permisos = permisosCrm(ADMINISTRAR), respuesta: object | null = RESPUESTA) {
  const ctl = configurarCrm();
  await conSesion(ctl, permisos);
  const f = TestBed.createComponent(EmbudoDeOportunidades);
  f.detectChanges();
  await asentar(f);
  if (respuesta) {
    ctl.expectOne(EMBUDO).flush(respuesta);
    await asentar(f);
  }
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

describe('Embudo (IT-439; SPEC-CRM-002 §6; AC-CRM-06)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('AC-CRM-06: una línea por etapa y moneda, sin total general ni suma entre monedas', async () => {
    const m = await montar();
    const lineas = Array.from(m.el.querySelectorAll('[data-moneda]')).map((l) =>
      Array.from(l.children).map((c) => (c.textContent ?? '').replace(/\s+/g, ' ').trim()),
    );
    expect(lineas).toEqual([
      [
        'MXN',
        '3 oportunidades',
        'Monto estimado: 1,000.00 MXN',
        'Ponderado (estimación): 250.50 MXN',
      ],
      [
        'USD',
        '1 oportunidad',
        'Monto estimado: 400.00 USD',
        'Ponderado (estimación): 100.1234 USD',
      ],
    ]);
    const t = m.el.textContent ?? '';
    expect(t).not.toContain('1,400');
    expect(t).not.toContain('Total');
    expect(m.el.querySelectorAll('[data-etapa]').length).toBe(2);
  });

  it('AC-CRM-06: el ponderado se rotula con el texto del servidor, tal cual', async () => {
    const m = await montar(permisosCrm(ADMINISTRAR), {
      ...RESPUESTA,
      rotuloDelPonderado: 'Rótulo de prueba del servidor.',
    });
    expect(m.el.querySelector('[data-rotulo]')?.textContent?.trim()).toBe(
      'Rótulo de prueba del servidor.',
    );
  });

  it('una etapa sin oportunidades lo dice', async () => {
    const m = await montar();
    expect(m.el.querySelectorAll('[data-sin-oportunidades]').length).toBe(1);
  });

  it('CP-PC2-01: sin etapas, con permiso de etapas ofrece configurarlas', async () => {
    const m = await montar(permisosCrm(ADMINISTRAR, ETAPAS_ADMIN), {
      etapas: [],
      rotuloDelPonderado: ROTULO,
    });
    expect(m.el.textContent).toContain('Aún no hay etapas en el embudo');
    expect(boton(m.el, 'Configurar las etapas')).not.toBeNull();
  });

  it('CP-PC2-01: sin etapas y sin permiso de etapas, un párrafo y ninguna acción', async () => {
    const m = await montar(permisosCrm(TODAS), { etapas: [], rotuloDelPonderado: ROTULO });
    expect(m.el.querySelector('[data-sin-etapas]')).not.toBeNull();
    expect(boton(m.el, 'Configurar')).toBeNull();
  });

  it('CP-PC2-01: cargando, y un error con reintento nunca es embudo vacío', async () => {
    const ctl = configurarCrm();
    await conSesion(ctl, permisosCrm(ADMINISTRAR));
    const f = TestBed.createComponent(EmbudoDeOportunidades);
    f.detectChanges();
    await asentar(f);
    const el = f.nativeElement as HTMLElement;
    expect(el.querySelector('[data-cargando]')).not.toBeNull();
    ctl.expectOne(EMBUDO).flush({ codigo: 'core.error' }, { status: 500, statusText: 'Error' });
    await asentar(f);
    expect(el.querySelector('[data-error]')).not.toBeNull();
    expect(el.querySelector('[data-etapa]')).toBeNull();
    expect(el.textContent).not.toContain('Aún no hay etapas');
    (el.querySelector('[data-reintentar]') as HTMLElement).click();
    await asentar(f);
    ctl.expectOne(EMBUDO).flush(RESPUESTA);
    await asentar(f);
    expect(el.querySelectorAll('[data-etapa]').length).toBe(2);
  });

  it('CP-PC2-01: sin permiso no pide nada y lo dice', async () => {
    const ctl = configurarCrm();
    await conSesion(ctl, permisosCrm(REGISTRAR));
    const f = TestBed.createComponent(EmbudoDeOportunidades);
    f.detectChanges();
    await asentar(f);
    ctl.expectNone(EMBUDO);
    expect((f.nativeElement as HTMLElement).textContent).toContain(
      'No tienes permiso para ver el embudo',
    );
  });

  it('axe: sin violaciones', async () => {
    const m = await montar();
    expect(await violacionesAxe(m.el)).toEqual([]);
  });
});
