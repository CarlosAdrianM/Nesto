using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nesto.Modulos.Cliente.Models;

namespace ClienteTests
{
    /// <summary>
    /// Retención de pedidos por NIF incorrecto (NestoAPI, Carlos 16/12/26): en el alta, con el país en España y un NIF que no tiene la
    /// forma de uno español, se pide el país del documento en vez de preguntarlo al censo.
    /// </summary>
    [TestClass]
    public class ReglaNifPaisAltaTests
    {
        [TestMethod]
        public void NifEspanol_SigueComoSiempre()
        {
            Assert.IsNull(ReglaNifPaisAlta.Motivo("12345678Z", "ES"), "DNI");
            Assert.IsNull(ReglaNifPaisAlta.Motivo("12.345.678-Z", "ES"), "DNI con puntos y guion");
            Assert.IsNull(ReglaNifPaisAlta.Motivo("X1234567L", null), "NIE");
            Assert.IsNull(ReglaNifPaisAlta.Motivo("B12345678", "ES"), "CIF");
            Assert.IsNull(ReglaNifPaisAlta.Motivo("ESB12345678", "ES"), "NIF-IVA español");
            Assert.IsNull(ReglaNifPaisAlta.Motivo(null, "ES"), "sin NIF");
        }

        [TestMethod]
        public void DocumentoExtranjeroConEspana_PideElPais()
        {
            StringAssert.Contains(ReglaNifPaisAlta.Motivo("PT123456789", "ES"), "elija en «País»");
            StringAssert.Contains(ReglaNifPaisAlta.Motivo("AB1234567", ""), "elija en «País»");
            StringAssert.Contains(ReglaNifPaisAlta.Motivo("123456", "ES"), "no tiene la forma");
        }

        [TestMethod]
        public void ConOtroPais_NoSeDiceNada()
        {
            Assert.IsNull(ReglaNifPaisAlta.Motivo("PT123456789", "PT"));
            Assert.IsNull(ReglaNifPaisAlta.Motivo("E1234567", "CN"));
        }
    }
}
