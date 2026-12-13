import { TestBed } from '@angular/core/testing';
import { violacionesAxe } from '@ui/pruebas/axe';
import { asentar, boton, conSesion, limpiar } from '../../pruebas/aplicacion';
import { ORDEN, TAL, configurarTaller, permisosTal } from './ayudas-de-prueba';
import { ExpedienteDeUnidad } from './expediente';
import { OrdenFicha } from './orden-ficha';

const URL = `${TAL}/unidades/u-1/expediente?pagina=1&tamano=20`;
const TODAS = ['tal.orden.consultar', 'tal.orden.consultar_todas', 'tal.importe.consultar'];
const garantia = (id: string, descripcion: string, activa: boolean, hasta: string) => ({
  id,
  ordenId: 'o-0',
  folio: 'S-000001',
  unidadId: 'u-1',
  lineaId: `l-${id}`,
  tipo: 'refaccion',
  descripcion,
  desde: '2026-11-01',
  vigenteHastaFecha: hasta,
  activa,
});
const EXPEDIENTE = {
  unidad: {
    id: 'u-1',
    tipoUnidadId: 't-1',
    identificador: 'ECO-1',
    descripcion: 'Unidad de prueba',
    medidaUso: 'kilometros',
    lecturaUso: 1500,
    estado: 'activa',
  },
  propietarioActual: { id: 'c-1', nombre: 'Cliente Ficticio' },
  ordenes: {
    total: 25,
    pagina: 1,
    tamano: 20,
    datos: [
      {
        id: 'o-2',
        folio: 'S-000002',
        fecha: '2026-12-10T10:00:00Z',
        estado: 'entregada',
        cliente: { id: 'c-1', nombre: 'Cliente Ficticio' },
        motivoIngreso: 'Ruido al frenar',
        lecturaUso: 1400,
        trabajos: [
          { codigo: 'MO-1', descripcion: 'Cambio de balatas', cantidad: 1, estado: 'realizada' },
        ],
        refacciones: [{ codigo: 'R-1', descripcion: 'Balata ficticia', cantidad: 2 }],
        totalAutorizado: 1234.5,
      },
      {
        id: 'o-1',
        folio: 'S-000001',
        fecha: '2026-12-01T10:00:00Z',
        estado: 'cancelada',
        motivo: 'El cliente no volvió',
      },
    ],
  },
  recomendaciones: [
    {
      hallazgoId: 'h-1',
      ordenId: 'o-2',
      folio: 'S-000002',
      descripcion: 'Revisar suspensión',
      gravedad: 'alta',
      fecha: '2026-12-10T11:00:00Z',
    },
  ],
  garantias: [
    garantia('g-1', 'Garantía que vence tarde', true, '2027-06-01'),
    garantia('g-2', 'Garantía que vence pronto', true, '2027-01-01'),
  ],
};

async function montar(permisos = TODAS) {
  const ctl = configurarTaller('u-1');
  await conSesion(ctl, permisosTal(...permisos));
  const f = TestBed.createComponent(ExpedienteDeUnidad);
  f.detectChanges();
  return { f, ctl, el: f.nativeElement as HTMLElement };
}
async function conDatos(permisos = TODAS) {
  const m = await montar(permisos);
  m.ctl.expectOne(URL).flush(EXPEDIENTE);
  await asentar(m.f);
  return m;
}

describe('Expediente de la unidad (IT-576; SPEC-TAL-001 §6.1, puntos 4 y 8)', () => {
  afterEach(() => limpiar());

  it('línea de tiempo, recomendaciones, garantías por vencimiento y axe', async () => {
    const m = await conDatos();
    const texto = m.el.textContent!;
    expect(texto).toContain('Cambio de balatas');
    expect(texto).toContain('Balata ficticia');
    expect(texto).toContain('Revisar suspensión');
    expect(texto).toContain('Gravedad alta');
    expect(
      Array.from(m.el.querySelectorAll('[data-garantia] strong')).map((e) => e.textContent),
    ).toEqual(['Garantía que vence pronto', 'Garantía que vence tarde']);
    const ordenes = m.el.querySelectorAll('[data-orden]');
    expect(ordenes[0].textContent).toContain('S-000002');
    expect(ordenes[1].textContent).toContain('El cliente no volvió');
    expect(ordenes[1].textContent).not.toContain('Trabajos');
    expect(m.el.querySelector('[data-orden] a')!.getAttribute('href')).toBe('/taller/ordenes/o-2');
    expect(await violacionesAxe(m.el)).toEqual([]);
  });

  it('el total autorizado solo se ve con «tal.importe.consultar», aunque llegue', async () => {
    const con = await conDatos();
    expect(con.el.querySelector('[data-total-autorizado]')!.textContent).toContain('1,234.50');
    limpiar();
    TestBed.resetTestingModule();
    const sin = await conDatos(['tal.orden.consultar', 'tal.orden.consultar_todas']);
    expect(sin.el.querySelector('[data-total-autorizado]')).toBeNull();
    expect(sin.el.textContent).not.toContain('1,234.50');
  });

  it('sin «tal.orden.consultar_todas» no se pide y lo dice', async () => {
    const m = await montar(['tal.orden.consultar']);
    await asentar(m.f);
    expect(m.el.querySelector('[data-sin-permiso]')).not.toBeNull();
    m.ctl.expectNone(URL);
  });

  it('pide la página siguiente', async () => {
    const m = await conDatos();
    boton(m.el, 'Siguiente')!.click();
    m.ctl.expectOne(`${TAL}/unidades/u-1/expediente?pagina=2&tamano=20`).flush(EXPEDIENTE);
  });

  it('404 y error con «Reintentar»', async () => {
    const m = await montar();
    m.ctl.expectOne(URL).flush({ codigo: 'x' }, { status: 404, statusText: 'x' });
    await asentar(m.f);
    expect(m.el.textContent).toContain('La unidad no existe en su empresa.');
    boton(m.el, 'Reintentar')!.click();
    m.ctl.expectOne(URL).flush(EXPEDIENTE);
  });
});

describe('Ficha y expediente (IT-576)', () => {
  afterEach(() => limpiar());

  async function ficha(permisos: string[]) {
    const ctl = configurarTaller('o-1');
    await conSesion(ctl, permisosTal(...permisos));
    const f = TestBed.createComponent(OrdenFicha);
    f.detectChanges();
    return { f, ctl, el: f.nativeElement as HTMLElement };
  }
  const contestar = async (m: Awaited<ReturnType<typeof ficha>>) => {
    m.ctl.expectOne(`${TAL}/ordenes/o-1`).flush(ORDEN);
    await asentar(m.f);
    m.ctl.match(() => true);
  };

  it('la ficha enlaza al expediente solo con «tal.orden.consultar_todas»', async () => {
    const con = await ficha(TODAS);
    await contestar(con);
    expect(con.el.querySelector('[data-expediente]')!.getAttribute('href')).toBe(
      '/taller/unidades/u-1',
    );
    limpiar();
    TestBed.resetTestingModule();
    const sin = await ficha(['tal.orden.consultar']);
    await contestar(sin);
    expect(sin.el.querySelector('[data-expediente]')).toBeNull();
  });

  it('una orden de otra sucursal (404) se dice, sin romper la pantalla', async () => {
    const m = await ficha(TODAS);
    m.ctl
      .expectOne(`${TAL}/ordenes/o-1`)
      .flush({ codigo: 'x' }, { status: 404, statusText: 'x' });
    await asentar(m.f);
    expect(m.el.querySelector('[data-no-existe]')!.textContent).toContain('no está en su sucursal');
    expect(boton(m.el, 'Volver a las órdenes')).not.toBeNull();
  });
});
