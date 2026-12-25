using System.Linq;
using System.Reactive.Linq;
using System.Threading.Tasks;
using EvaluacionesApp.Desktop.Features.Students;
using EvaluacionesApp.Desktop.Persistence;
using EvaluacionesApp.Tests.Support;
using Xunit;

namespace EvaluacionesApp.Tests;

public class StudentListTests
{
    [Theory]
    [InlineData("García Romero, Lucía", "Lucía", "García Romero")]
    [InlineData("García\tRomero\tLucía", "Lucía", "García Romero")]
    [InlineData("García Romero;Lucía", "Lucía", "García Romero")]
    [InlineData("1. García Romero, Lucía", "Lucía", "García Romero")]
    [InlineData("12\tGarcía Romero\tMaría José", "María José", "García Romero")]
    [InlineData("3\tGarcía Romero, Lucía", "Lucía", "García Romero")]
    [InlineData("\"García Romero, Lucía\"", "Lucía", "García Romero")]
    [InlineData("  Lucía   García  Romero ", "Lucía", "García Romero")]
    [InlineData("Lucía", "Lucía", "")]
    public void Parses_common_formats(string line, string firstName, string lastName)
    {
        Assert.Equal(new ParsedStudent(firstName, lastName), Assert.Single(StudentListParser.Parse(line)));
    }

    [Fact]
    public void Skips_blank_lines_and_headers()
    {
        var students = StudentListParser.Parse("Nº\tApellidos\tNombre\r\n1\tDíaz Vega\tMateo\r\n\r\n2\tGil\tAna\r\n");

        Assert.Equal(["Díaz Vega, Mateo", "Gil, Ana"], students.Select(student => student.FullName));
    }

    [Fact]
    public async Task List_omits_students_already_in_the_class()
    {
        var list = new StudentListViewModel(["Gil, Ana"]);
        Assert.False(await list.CanAdd.FirstAsync());

        list.Text = "gil, ana\nDíaz Vega, Mateo";

        Assert.True(await list.CanAdd.FirstAsync());
        Assert.Equal("Se añadirá 1 alumno. 1 ya está en la clase y se omite.", list.Summary);
        var student = Assert.Single(list.CreateStudents());
        Assert.Equal("Mateo", student.FirstName);
        Assert.NotEmpty(student.Id);
    }
}
