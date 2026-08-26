using System.Linq.Expressions;

namespace Kapok.BusinessLayer.FilterParsing;

internal interface IExpressionHelper
{
    Expression GenerateAdd(Expression left, Expression right);

    Expression GenerateStringConcat(Expression left, Expression right);

    Expression GenerateSubtract(Expression left, Expression right);
}
