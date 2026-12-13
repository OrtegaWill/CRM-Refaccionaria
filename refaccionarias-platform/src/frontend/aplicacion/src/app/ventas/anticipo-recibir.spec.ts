import { TestBed } from '@angular/core/testing';
import { DATOS_SUPERPOSICION, RefSuperposicion, SuperposicionServicio } from '@ui';
import { violacionesAxe } from '@ui/pruebas/axe';
import { of } from 'rxjs';
import {
  API,
  asentar,
  boton,
  campoPorEtiqueta,
  configurar,
  conSesion,
  escribir,
  limpiar,
} from '../../pruebas/aplicacion';
import { pagina, permisos } from '../../pruebas/ter-cat';
import { AnticipoRecibir } from './anticipo-recibir';

const URL = `${API}/tal/ordenes?pagina=1&tamano=20&q=OS-0001&abiertas=true`;
const ETIQUETA = 'Folio de la orden de taller (opcional)';
const orden = (id: string, folio: string, clienteId = 'cl-1') => ({
  id,
  folio,
  estado: 'en_proceso',
  cliente: { id: clienteId, nombre: 'Cliente de prueba' },
  unidad: { identificador: 'UNIDAD-1', descripcion: null },
  motivoIngreso: 'Prueba',
  sinAceptacion: false,
  creadoEn: '2026-12-10T10:00:00-06:00',
});

async function montar(o: { taller?: boolean; datos?: boolean; permisos?: string[] } = {}) {
  const cerrar = vi.fn();
  const ctl = configurar([], { banderas: { anticipos: true, taller: o.taller ?? true } }, [
    { provide: RefSuperposicion, useValue: { cerrar } },
    {
      provide: DATOS_SUPERPOSICION,
      useValue: (o.datos ?? true) ? { conOrdenDeTaller: true } : undefined,
    },
  ]);
  await conSesion(
    ctl,
    permisos(...(o.permisos ?? ['ven.anticipo.recibir', 'tal.orden.consultar'])),
  );
  const f = TestBed.createComponent(AnticipoRecibir);
  await asentar(f);
  const el = f.nativeElement as HTMLElement;
  const cliente = vi.spyOn(TestBed.inject(SuperposicionServicio), 'abrirDialogo');
  const elegirCliente = async (id: string) => {
    cliente.mockReturnValue({
      cerrado: of({ cliente: { id, nombre: 'Cliente de prueba' } }),
    } as never);
    el.querySelector<HTMLButtonElement>('[data-elegir-cliente]')!.click();
    await asentar(f);
  };
  return { f, ctl, el, cerrar, elegirCliente };
}
type M = Awaited<ReturnType<typeof montar>>;

async function capturar(m: M) {
  await m.elegirCliente('cl-1');
  escribir(campoPorEtiqueta(m.el, 'Importe del anticipo'), '500');
  await asentar(m.f);
}
async function buscar(m: M, folio = 'OS-0001') {
  escribir(campoPorEtiqueta(m.el, ETIQUETA), folio);
  await asentar(m.f);
  boton(m.el, 'Buscar orden')!.click();
  await asentar(m.f);
}
const continuar = (m: M) => m.el.querySelector<HTMLButtonElement>('[data-continuar]')!;

describe('Recibir anticipo: orden de taller (IT-569; SPEC-TAL-004 §6.1, T6)', () => {
  afterEach(limpiar);

  it('busca por folio entre las abiertas y entrega el origen de la orden elegida', async () => {
    const m = await montar();
    await capturar(m);
    await buscar(m);
    m.ctl.expectOne(URL).flush(pagina([orden('or-1', 'OS-0001'), orden('or-2', 'OS-00010')]));
    await asentar(m.f);
    expect(await violacionesAxe(m.el)).toEqual([]);
    m.el.querySelector<HTMLButtonElement>('[data-orden="OS-00010"]')!.click();
    await asentar(m.f);
    continuar(m).click();
    expect(m.cerrar).toHaveBeenCalledWith({
      cliente: { id: 'cl-1', nombre: 'Cliente de prueba' },
      importe: 500,
      origenTipo: 'tal.orden',
      origenId: 'or-2',
    });
  });

  it('sin folio no manda origen; con un folio escrito sin elegir no deja continuar', async () => {
    const m = await montar();
    await capturar(m);
    escribir(campoPorEtiqueta(m.el, ETIQUETA), 'OS-0001');
    await asentar(m.f);
    expect(continuar(m).disabled).toBe(true);
    escribir(campoPorEtiqueta(m.el, ETIQUETA), '');
    await asentar(m.f);
    continuar(m).click();
    expect(m.cerrar).toHaveBeenCalledWith({
      cliente: { id: 'cl-1', nombre: 'Cliente de prueba' },
      importe: 500,
    });
  });

  it('no ofrece la orden de otro cliente ni la que solo coincide por otro dato', async () => {
    const m = await montar();
    await capturar(m);
    await buscar(m);
    m.ctl
      .expectOne(URL)
      .flush(pagina([orden('or-9', 'OS-0001', 'cl-2'), orden('or-8', 'OS-7777')]));
    await asentar(m.f);
    expect(m.el.querySelector('[data-orden]')).toBeNull();
    expect(m.el.textContent).toContain('Esa orden es de otro cliente.');
  });

  it('no ofrece la orden en lista_entrega: ya está cerrada', async () => {
    const m = await montar();
    await capturar(m);
    await buscar(m);
    m.ctl.expectOne(URL).flush(pagina([{ ...orden('or-1', 'OS-0001'), estado: 'lista_entrega' }]));
    await asentar(m.f);
    expect(m.el.querySelector('[data-orden]')).toBeNull();
    expect(m.el.textContent).toContain('No hay una orden abierta con ese folio.');
  });

  it('cambiar de cliente quita la orden elegida', async () => {
    const m = await montar();
    await capturar(m);
    await buscar(m);
    m.ctl.expectOne(URL).flush(pagina([orden('or-1', 'OS-0001')]));
    await asentar(m.f);
    m.el.querySelector<HTMLButtonElement>('[data-orden="OS-0001"]')!.click();
    await asentar(m.f);
    await m.elegirCliente('cl-2');
    continuar(m).click();
    expect(m.cerrar).toHaveBeenCalledWith({
      cliente: { id: 'cl-2', nombre: 'Cliente de prueba' },
      importe: 500,
    });
  });

  it('la respuesta de un folio anterior no se ofrece', async () => {
    const m = await montar();
    await capturar(m);
    await buscar(m);
    const vieja = m.ctl.expectOne(URL);
    escribir(campoPorEtiqueta(m.el, ETIQUETA), 'OS-0002');
    await asentar(m.f);
    vieja.flush(pagina([orden('or-1', 'OS-0001')]));
    await asentar(m.f);
    expect(m.el.querySelector('[data-orden]')).toBeNull();
  });

  it.each([
    ['taller apagado', { taller: false }],
    ['sin tal.orden.consultar', { permisos: ['ven.anticipo.recibir'] }],
    ['quien abre no envía el origen', { datos: false }],
  ])('no ofrece buscar la orden: %s', async (_, o) => {
    const m = await montar(o);
    expect(m.el.textContent).not.toContain('orden de taller');
  });
});
