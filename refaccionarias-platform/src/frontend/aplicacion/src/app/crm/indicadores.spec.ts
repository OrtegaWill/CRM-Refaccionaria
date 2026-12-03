import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import {
  asentar,
  boton,
  conSesion,
  limpiar,
  simularMedidasDeTabla,
} from '../../pruebas/aplicacion';
import { CRM, PENDIENTES, REGISTRAR, TODAS, configurarCrm, permisosCrm } from './ayudas-de-prueba';
import { Indicadores } from './indicadores';
import { mesEnCurso } from './fechas';

const MES = mesEnCurso(new Date());
// La fecha de la sucursal la da /pendientes (literales propios: febrero de un año bisiesto, lejos del reloj de la PC).
const URL1 = `${CRM}/indicadores?desde=2028-02-01&hasta=2028-02-29`;
const URL_PC = `${CRM}/indicadores?desde=${MES.desde}&hasta=${MES.hasta}`;
const DATOS = {
  periodo: { desde: MES.desde, hasta: MES.hasta, zona: 'America/Mexico_City' },
  tareas: {
    abiertas: 7,
    vencidas: 3,
    porResponsable: [
      { responsable: { id: 'u-1', nombre: 'Luis Prueba' }, abiertas: 4, vencidas: 2 },
      { responsable: { id: 'u-2', nombre: 'Marta Prueba' }, abiertas: 3, vencidas: 1 },
    ],
  },
  documentos: [
    {
      tipo: 'ven.cotizacion',
      titulo: 'Cotizaciones',
      convertidas: 3,
      vencidas: 1,
      perdidas: 0,
      cerradas: 4,
      conversion: 75,
    },
  ],
};

async function montar(permisos = permisosCrm(REGISTRAR, TODAS)) {
  const ctl = configurarCrm();
  await conSesion(ctl, permisos);
  const f = TestBed.createComponent(Indicadores);
  f.detectChanges();
  await asentar(f);
  if (permisos.some((p) => p.permiso === TODAS)) {
    ctl.expectOne(`${CRM}/pendientes`).flush({ ...PENDIENTES, fecha: '2028-02-10' });
    await asentar(f);
  }
  return { f, ctl, el: f.nativeElement as HTMLElement };
}

describe('Indicadores (IT-061; SPEC-CRM-001 §6.1, ruta 13; P20)', () => {
  let restaurar: () => void;
  beforeEach(() => (restaurar = simularMedidasDeTabla()));
  afterEach(() => {
    limpiar();
    restaurar();
  });

  it('abre en el mes en curso y muestra las cifras del servidor tal cual', async () => {
    const m = await montar();
    m.ctl.expectOne(URL1).flush(DATOS);
    await asentar(m.f);
    expect(m.el.querySelector('[data-tarjeta-vencidas]')?.textContent).toContain('3');
    expect(m.el.querySelector('[data-tarjeta-conversion]')?.textContent).toContain('75 %');
    expect(m.el.textContent).toContain('Luis Prueba');
    expect(m.el.textContent).toContain('Marta Prueba');
  });

  it('el mes en curso sale de la fecha de la sucursal, no del reloj de la PC', async () => {
    const m = await montar();
    m.ctl.expectOne(URL1).flush(DATOS);
    await asentar(m.f);
    const campos = m.el.querySelectorAll<HTMLInputElement>('ui-campo input');
    expect(campos[0].value).toBe('2028-02-01');
    expect(campos[1].value).toBe('2028-02-29');
  });

  it('si no se sabe la fecha de la sucursal, el mes sale del reloj de la PC y se puede cambiar', async () => {
    const ctl = configurarCrm();
    await conSesion(ctl, permisosCrm(REGISTRAR, TODAS));
    const f = TestBed.createComponent(Indicadores);
    f.detectChanges();
    await asentar(f);
    ctl.expectOne(`${CRM}/pendientes`).flush({}, { status: 500, statusText: 'x' });
    await asentar(f);
    ctl.expectOne(URL_PC).flush(DATOS);
  });

  it('conversion null es «Sin cierres», no un cero', async () => {
    const m = await montar();
    m.ctl.expectOne(URL1).flush({
      ...DATOS,
      documentos: [
        { ...DATOS.documentos[0], convertidas: 0, vencidas: 0, cerradas: 0, conversion: null },
      ],
    });
    await asentar(m.f);
    const t = m.el.querySelector('[data-tarjeta-conversion]')?.textContent ?? '';
    expect(t).toContain('Sin cierres');
    expect(t).not.toContain('0 %');
  });

  it('un error no se pinta como ceros: aviso con «Reintentar»', async () => {
    const m = await montar();
    m.ctl.expectOne(URL1).flush({}, { status: 500, statusText: 'x' });
    await asentar(m.f);
    expect(m.el.querySelector('[data-error]')).not.toBeNull();
    expect(m.el.querySelector('[data-tarjeta-vencidas]')).toBeNull();
    boton(m.el, 'Reintentar')?.click();
    await asentar(m.f);
    m.ctl.expectOne(URL1).flush(DATOS);
  });

  it('un periodo de más de 366 días no sale y se explica en su campo', async () => {
    const m = await montar();
    m.ctl.expectOne(URL1).flush(DATOS);
    await asentar(m.f);
    const campos = m.el.querySelectorAll<HTMLInputElement>('ui-campo input');
    campos[0].value = '2025-01-01';
    campos[0].dispatchEvent(new Event('input', { bubbles: true }));
    campos[1].value = '2026-12-31';
    campos[1].dispatchEvent(new Event('input', { bubbles: true }));
    boton(m.el, 'Consultar')?.click();
    await asentar(m.f);
    m.ctl.expectNone((r) => r.url === `${CRM}/indicadores`);
    expect(m.el.textContent).toContain('El periodo no puede pasar de 366 días.');
  });

  it('sin consultar_todas no se consulta nada', async () => {
    const m = await montar(permisosCrm(REGISTRAR));
    expect(m.el.textContent).toContain('No tienes permiso para ver los indicadores');
    m.ctl.expectNone((r) => r.url === `${CRM}/indicadores`);
  });

  it('axe', async () => {
    const m = await montar();
    m.ctl.expectOne(URL1).flush(DATOS);
    await asentar(m.f);
    expect(await violacionesAxe(m.el)).toEqual([]);
  });
});
