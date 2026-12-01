using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

namespace CPXX
{
    internal class ParserFactory
    {
        List<IParser> parseFiles = new();
        
        // 添加解析类
        public ParserFactory()
        {
        }

        public IParser GetParser(string parser_name)
        {
            IParser parser = parseFiles.Find(x => x.ParserName == parser_name);
            
            if (parser != null)
            {
                return parser;
            }

            Assembly assembly = Assembly.GetExecutingAssembly(); // 获取当前程序集 
            if (assembly.CreateInstance("CPXX.Parser" + parser_name) is not IParser created) // 按命名约定反射创建解析器实例
            {
                return null;
            }
            parseFiles.Add(created);
            return created;
        }
    }
}
