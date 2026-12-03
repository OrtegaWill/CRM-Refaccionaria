import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import {
  asentar,
  boton,
  capa,
  conSesion,
  escribir,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { VEN, configurarVen } from '../../pruebas/ven';
import { Cotizaciones } from '../ventas/cotizaciones';
import { CRM } from './ayudas-de-prueba';

// IT-061, parte 2 (SPEC-CRM-001 §6.1, punto 10): «Abrir cotización» (`?id=`) y «Registrar seguimiento» en el detalle.
const COT_URL = `${VEN}/cotizaciones`;
const COT = {
  id: 'cot-1',
  folio: 'C-000001',
  estado: 'abierta',
  cliente: { id: 'cl-1', nombre: 'Cliente de prueba' },
  vigenteHasta: '2999-12-31',
  moneda: 'MXN',
  preciosConImpuesto: false,
  subtotal: 140,
  descuentoTotal: 0,
  impuestos: 22.4,
  total: 162.4,
  lineas: [],
  conversiones: [],
  perdida: null,
  creadaPor: { id: 'u-1', nombre: 'Vendedora de prueba' },
  creadaEn: '2026-12-01T09:30:00-06:00',
  version: 3,
};
const COTIZAR = ['ven.cotizacion.crear'];

async function montar(opciones: {
  crm: boolean;
  permisos: string[];
  id?: string;
  lista?: object[];
}) {
  const ctl = configurarVen([], {
    banderas: { venPos: true, cotizaciones: true, crm: opciones.crm },
  });
  // La dirección real: `?id=` llega por la ruta activada, como cuando se navega desde «Abrir cotización».
  await TestBed.inject(Router).navigateByUrl(opciones.id ? `/?id=${opciones.id}` : '/');
  await conSesion(ctl, permisos(...opciones.permisos));
  const f = TestBed.createComponent(Cotizaciones);
  f.detectChanges();
  await asentar(f);
  if (opciones.permisos.some((p) => p.startsWith('ven.')))
    ctl.expectOne(`${COT_URL}?pagina=1&tamano=50`).flush(pagina(opciones.lista ?? []));
  await asentar(f);
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

describe('Cotizaciones desde seguimiento (IT-061, parte 2)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('?id= abre el detalle de esa cotización', async () => {
    const m = await montar({ crm: true, permisos: COTIZAR, id: 'cot-1' });
    m.ctl.expectOne(`${COT_URL}/cot-1`).flush(COT);
    await asentar(m.f);
    expect(capa().textContent).toContain('Vigente hasta 2999-12-31');
    expect(capa().textContent).toContain('C-000001');
  });

  it('con la bandera `crm` apagada, ?id= no abre nada ni pide la cotización', async () => {
    const m = await montar({ crm: false, permisos: COTIZAR, id: 'cot-1' });
    m.ctl.expectNone((r) => r.url === `${COT_URL}/cot-1`);
  });

  it('?id= sin permiso de cotizaciones no abre nada ni pide la cotización', async () => {
    const m = await montar({ crm: true, permisos: ['ter.tercero.consultar'], id: 'cot-1' });
    m.ctl.expectNone((r) => r.url === `${COT_URL}/cot-1`);
  });

  it('«Registrar seguimiento»: cliente y documento puestos, un solo panel, cuerpo exacto', async () => {
    const m = await montar({
      crm: true,
      permisos: [...COTIZAR, 'crm.actividad.registrar'],
      id: 'cot-1',
    });
    m.ctl.expectOne(`${COT_URL}/cot-1`).flush(COT);
    await asentar(m.f);
    boton(capa(), 'Registrar seguimiento')?.click();
    // El panel de registro se carga bajo demanda (import()).
    for (let i = 0; i < 5; i++) {
      await new Promise((r) => setTimeout(r, 20));
      await asentar(m.f);
    }
    m.ctl
      .match((r) => r.url.includes('/ter/terceros/cl-1/contactos'))
      .forEach((c) => c.flush(pagina([])));
    await asentar(m.f);
    expect(document.querySelectorAll('.ui-panel-lateral')).toHaveLength(1);
    expect(capa().textContent).toContain('Cliente de prueba');
    expect(capa().textContent).toContain('C-000001');
    escribir(capa().querySelector('textarea'), 'Pidió ajustar el precio');
    await asentar(m.f);
    boton(capa(), 'Guardar')?.click();
    await asentar(m.f);
    const r = m.ctl.expectOne(`${CRM}/interacciones`);
    expect(r.request.body).toEqual({
      terceroId: 'cl-1',
      tipo: 'llamada',
      resumen: 'Pidió ajustar el precio',
      relacionado: { tipo: 'ven.cotizacion', id: 'cot-1' },
    });
    expect(r.request.headers.get('Idempotency-Key')).toBeTruthy();
  });

  it('sin la bandera crm, o sin el permiso de registrar, el detalle no ofrece seguimiento', async () => {
    const apagada = await montar({
      crm: false,
      permisos: [...COTIZAR, 'crm.actividad.registrar'],
      lista: [COT],
    });
    boton(apagada.el, 'Ver cotización C-000001')?.click();
    await asentar(apagada.f);
    apagada.ctl.expectOne(`${COT_URL}/cot-1`).flush(COT);
    await asentar(apagada.f);
    expect(boton(capa(), 'Registrar seguimiento')).toBeNull();
    expect(capa().querySelector('[data-pdf]')).not.toBeNull();
  });

  it('encendida pero sin crm.actividad.registrar, tampoco', async () => {
    const m = await montar({ crm: true, permisos: COTIZAR, id: 'cot-1' });
    m.ctl.expectOne(`${COT_URL}/cot-1`).flush(COT);
    await asentar(m.f);
    expect(boton(capa(), 'Registrar seguimiento')).toBeNull();
    expect(capa().querySelector('[data-pdf]')).not.toBeNull();
  });
});
