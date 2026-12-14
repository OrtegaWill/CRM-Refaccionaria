import { TestBed } from '@angular/core/testing';
import { VentasServicio } from '@nucleo/ventas';
import { esUuidV7 } from '@nucleo/comun/identificadores';
import { asentar, configurar } from '../../pruebas/aplicacion';
import { VEN, calculoDePrueba, responderCalculos } from '../../pruebas/ven';
import { CarritoDeVenta } from './carrito';

function nuevo() {
  const ctl = configurar([], { banderas: { venPos: true } });
  return { ctl, c: new CarritoDeVenta(TestBed.inject(VentasServicio)) };
}
const A = { conceptoId: 'c-1', codigo: 'COD-001', nombre: 'Uno' };
const tick = () => new Promise((r) => setTimeout(r, 5));

describe('Ticket de venta (IT-033; SPEC-VEN-001 §6.1)', () => {
  it('el documento y las líneas llevan identificadores UUID v7 que se conservan mientras sea la misma venta', async () => {
    const { ctl, c } = nuevo();
    const doc = c.documentoId();
    c.agregar(A);
    c.agregar({ conceptoId: 'c-2', codigo: 'COD-002', nombre: 'Dos' });
    const ids = c.lineas().map((l) => l.lineaId);
    expect(esUuidV7(doc) && ids.every(esUuidV7) && new Set(ids).size === 2).toBe(true);
    c.cambiarCantidad(ids[0], 3);
    expect(c.documentoId()).toBe(doc);
    expect(c.lineas().map((l) => l.lineaId)).toEqual(ids);
    ctl.match(`${VEN}/precios/calcular`);
    c.limpiar();
    expect(c.documentoId()).not.toBe(doc);
  });

  it('un mismo producto suma la cantidad con decimales exactos (0.1 + 0.2 = 0.3)', () => {
    const { ctl, c } = nuevo();
    c.agregar(A, 0.1);
    c.agregar(A, 0.2);
    expect(c.lineas()).toHaveLength(1);
    expect(c.lineas()[0].cantidad).toBe(0.3);
    ctl.match(`${VEN}/precios/calcular`);
  });

  it('precio a mano y descuento a mano nunca van juntos (BR-VEN-004)', () => {
    const { ctl, c } = nuevo();
    c.agregar(A);
    const id = c.lineas()[0].lineaId;
    c.fijarAjuste(id, { descuentoManual: 10 });
    c.fijarAjuste(id, { precioManual: 90, descuentoManual: 10 });
    expect(c.lineas()[0].precioManual).toBe(90);
    expect(c.lineas()[0].descuentoManual).toBeUndefined();
    c.fijarAjuste(id, {});
    expect(c.lineas()[0].precioManual).toBeUndefined();
    ctl.match(`${VEN}/precios/calcular`);
  });

  it('la petición de venta lleva el total del servidor y ningún precio, descuento ni importe calculado aquí', async () => {
    const { ctl, c } = nuevo();
    c.agregar(A, 3);
    expect(c.peticionDeVenta()).toBeNull();
    const q = ctl.expectOne(`${VEN}/precios/calcular`);
    expect(q.request.body.lineas[0]).toEqual({
      lineaId: c.lineas()[0].lineaId,
      conceptoId: 'c-1',
      cantidad: 3,
    });
    q.flush(calculoDePrueba(q.request.body.lineas));
    await tick();
    const p = c.peticionDeVenta();
    expect(p?.totalEsperado).toBe(348);
    expect(JSON.stringify(p)).not.toMatch(/precioUnitario|importe|precioAplicado|"descuento"/);
    expect(p?.aCredito).toBe(false);
  });

  it('BR-TER-005 y BR-FIN-002: con crédito marcado y sin cliente, la petición no pide crédito (nunca va aCredito: true)', async () => {
    const { ctl, c } = nuevo();
    c.agregar(A, 3);
    ctl
      .expectOne(`${VEN}/precios/calcular`)
      .flush(calculoDePrueba([{ lineaId: c.lineas()[0].lineaId, conceptoId: 'c-1', cantidad: 3 }]));
    await tick();
    c.aCredito.set(true); // el crédito quedó marcado y no hay cliente (público en general)
    expect(c.cliente()).toBeNull();
    const p = c.peticionDeVenta();
    expect(p?.totalEsperado).toBe(348);
    expect(p?.aCredito).toBe(false);
    expect(p).not.toHaveProperty('clienteId');
    c.fijarCliente({ id: 'cli-1', nombre: 'Cliente de prueba' });
    responderCalculos(ctl);
    await tick();
    c.aCredito.set(true);
    expect(c.peticionDeVenta()?.aCredito).toBe(true); // con cliente sí
  });

  it('cambiar el ticket invalida el total: no se puede cobrar con un cálculo viejo', async () => {
    const { ctl, c } = nuevo();
    c.agregar(A);
    responderCalculos(ctl);
    await tick();
    expect(c.total()).toBe(116);
    c.agregar(A);
    expect(c.total()).toBeNull();
    expect(c.peticionDeVenta()).toBeNull();
    responderCalculos(ctl);
    await tick();
    expect(c.total()).toBe(232);
  });

  it('un error del cálculo (sin precio) se dice y no hay total', async () => {
    const { ctl, c } = nuevo();
    c.agregar(A);
    ctl
      .expectOne(`${VEN}/precios/calcular`)
      .flush({ codigo: 'ven.precio.sin_precio' }, { status: 422, statusText: 'x' });
    await tick();
    expect(c.errorDeCalculo()?.mensaje).toContain('no tiene precio vigente');
    expect(c.listoParaCobrar()).toBe(false);
    void asentar;
  });

  it('congelado: nada se edita ni se pide', () => {
    const { ctl, c } = nuevo();
    c.agregar(A);
    ctl.match(`${VEN}/precios/calcular`);
    c.congelado.set(true);
    c.agregar(A);
    c.quitar(c.lineas()[0].lineaId);
    c.cambiarCantidad(c.lineas()[0].lineaId, 9);
    expect(c.lineas()).toHaveLength(1);
    expect(c.lineas()[0].cantidad).toBe(1);
    ctl.expectNone(`${VEN}/precios/calcular`);
  });
});

describe('Contexto de la búsqueda en el ticket (IT-208; SPEC-VEN-002 §14.5)', () => {
  const B = { conceptoId: 'c-2', codigo: 'COD-002', nombre: 'Dos' };
  const X = { tipo: 'prueba.tipo', id: 'id-1', texto: 'Contexto de prueba' };

  it('la entrada arma un ticket nuevo con cantidad 1 y las repetidas se suman', () => {
    const { ctl, c } = nuevo();
    c.agregar(B, 9);
    c.cargarDeEntrada([A, B, A], X);
    expect(c.lineas().map((l) => [l.conceptoId, l.cantidad])).toEqual([
      ['c-1', 2],
      ['c-2', 1],
    ]);
    expect(c.contexto()).toEqual(X);
    ctl.match(`${VEN}/precios/calcular`);
  });

  it('se conserva mientras quede una línea con la que llegó; al quitar la última se descarta', () => {
    const { ctl, c } = nuevo();
    c.cargarDeEntrada([A, B], X);
    c.agregar({ conceptoId: 'c-3', codigo: 'COD-003', nombre: 'Tres' });
    const [uno, dos] = c.lineas().map((l) => l.lineaId);
    c.quitar(uno!);
    expect(c.contexto()).toEqual(X);
    c.quitar(dos!);
    expect(c.lineas()).toHaveLength(1);
    expect(c.contexto()).toBeNull();
    ctl.match(`${VEN}/precios/calcular`);
  });

  it('SPEC-VEN-002 §14.8-8: no viaja en el cálculo ni en la venta; sí al crear', async () => {
    const { ctl, c } = nuevo();
    c.cargarDeEntrada([A], X);
    const q = ctl.expectOne(`${VEN}/precios/calcular`);
    expect(JSON.stringify(q.request.body)).not.toContain('contexto');
    q.flush(calculoDePrueba(q.request.body.lineas));
    await tick();
    expect(JSON.stringify(c.peticionDeVenta())).not.toContain('contexto');
    expect(c.contextoAlCrear()).toEqual({ contextoDeBusqueda: X });
  });

  it('cambiar de cliente lo conserva; empezar otro ticket lo borra', () => {
    const { ctl, c } = nuevo();
    c.cargarDeEntrada([A], X);
    c.fijarCliente({ id: 'cl-1', nombre: 'Cliente de prueba' });
    expect(c.contexto()).toEqual(X);
    c.limpiar();
    expect(c.contexto()).toBeNull();
    expect(c.contextoAlCrear()).toEqual({});
    ctl.match(`${VEN}/precios/calcular`);
  });
});

describe('IT-351 U5, diseño §5: una línea quitada se puede reponer', () => {
  const tres = () => {
    const x = nuevo();
    x.c.agregar(A, 2);
    x.c.agregar({ conceptoId: 'c-2', codigo: 'COD-002', nombre: 'Dos' });
    x.c.agregar({ conceptoId: 'c-3', codigo: 'COD-003', nombre: 'Tres' });
    return x;
  };

  it('vuelve completa, en su posición, y pide un cálculo nuevo', () => {
    const { ctl, c } = tres();
    c.fijarAjuste(c.lineas()[1].lineaId, { descuentoManual: 10 });
    const antes = c.lineas();
    c.quitar(antes[1].lineaId);
    expect(c.quitada()?.linea).toEqual(antes[1]);
    ctl.match(`${VEN}/precios/calcular`);
    c.reponer();
    expect(c.lineas()).toEqual(antes);
    expect(c.quitada()).toBeNull();
    expect(ctl.match(`${VEN}/precios/calcular`)).toHaveLength(1);
  });

  it('congelado no repone; un ticket nuevo ya no ofrece la línea', () => {
    const { ctl, c } = tres();
    c.quitar(c.lineas()[0].lineaId);
    c.congelado.set(true);
    c.reponer();
    expect(c.lineas()).toHaveLength(2);
    c.congelado.set(false);
    c.limpiar();
    expect(c.quitada()).toBeNull();
    c.reponer();
    expect(c.lineas()).toHaveLength(0);
    ctl.match(`${VEN}/precios/calcular`);
  });

  it('SPEC-VEN-002 §14.5: reponer la última línea llegada devuelve el contexto descartado', () => {
    const { ctl, c } = nuevo();
    const contexto = { tipo: 'texto', texto: 'balatas' } as never;
    c.cargarDeEntrada([A], contexto);
    c.quitar(c.lineas()[0].lineaId);
    expect(c.contexto()).toBeNull();
    c.reponer();
    expect(c.contexto()).toEqual(contexto);
    c.quitar(c.lineas()[0].lineaId);
    expect(c.contexto()).toBeNull();
    ctl.match(`${VEN}/precios/calcular`);
  });
});

describe('IT-612: la unidad del cliente en la venta (SPEC-VEN-004 §5)', () => {
  const conCalculo = async () => {
    const x = nuevo();
    x.c.agregar(A);
    x.c.fijarCliente({ id: 'cl-1', nombre: 'Cliente de prueba' });
    for (const q of x.ctl.match(`${VEN}/precios/calcular`))
      q.flush(calculoDePrueba(q.request.body.lineas));
    await tick();
    return x;
  };

  it('la venta lleva `unidadId` si se eligió, y no la clave si no', async () => {
    const { c } = await conCalculo();
    expect(Object.keys(c.peticionDeVenta() ?? {})).not.toContain('unidadId');
    c.unidadId.set('un-1');
    expect(c.peticionDeVenta()?.unidadId).toBe('un-1');
  });

  it('cambiar de cliente la quita; el mismo cliente la conserva', async () => {
    const { ctl, c } = await conCalculo();
    c.unidadId.set('un-1');
    c.fijarCliente({ id: 'cl-1', nombre: 'Cliente de prueba' });
    expect(c.unidadId()).toBe('un-1');
    c.fijarCliente({ id: 'cl-2', nombre: 'Otro cliente' });
    expect(c.unidadId()).toBeNull();
    ctl.match(`${VEN}/precios/calcular`);
  });

  it('convertir una cotización toma su unidad; sin ella queda vacía', () => {
    const { ctl, c } = nuevo();
    const prep = {
      cotizacionId: 'cot-1',
      folio: 'C-000001',
      venta: {
        clienteId: 'cl-1',
        lineas: [{ conceptoId: 'c-1', cantidad: 1, cotizacionLineaId: 'l-1' }],
      },
    };
    const cliente = { id: 'cl-1', nombre: 'Cliente de prueba' };
    c.cargarParaConvertir(prep, cliente, new Map(), 'un-7');
    expect(c.unidadId()).toBe('un-7');
    c.cargarParaConvertir(prep, cliente, new Map());
    expect(c.unidadId()).toBeNull();
    ctl.match(`${VEN}/precios/calcular`);
  });
});
