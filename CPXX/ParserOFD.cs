using System;
using System.Collections.Generic;
using System.Dynamic;
using System.Globalization;
using System.IO;
using System.Text;

namespace CPXX
{
    class ParserOFD : IParser
    {
        // 列计划：加载时算好，避免每行重复查找和计算
        private sealed class ColPlan
        {
            public FileCol Col;
            public int Offset;
            public decimal Divisor;
            public string Format;
        }

        public ParserOFD()
        { }

        string IParser.ParserName => "OFD";

        bool IParser.ParseFile(string filename, FileDefine fdefine, Dictionary<BlockDefine, List<ExpandoObject>> blDict)
        {
            // 数据存放定义
            blDict.Clear();

            BlockDefine bdefine = fdefine.blockDefines[0];

            Encoding gbk = Encoding.GetEncoding("GBK");
            byte[] info = File.ReadAllBytes(filename);

            // OFD的特别处理，当作文本读取，跳过头部定义
            // 前9行是固定头，第10行是字段数；字段名行后是记录数；最后一个文件结束行跳过

            int pos = 0;
            for (int line = 0; line < 9; line++)
            {
                ScanLine(info, ref pos, out _, out _);
            }

            // 存在非必须字段，文件里可能没有，保存下文件里提供的字段
            ScanLine(info, ref pos, out int start, out int length);
            int colsCount = int.Parse(gbk.GetString(info, start, length));

            HashSet<string> fileCols = new(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < colsCount; i++)
            {
                ScanLine(info, ref pos, out start, out length);
                // 不规范的大小写头，用忽略大小写比较
                fileCols.Add(gbk.GetString(info, start, length).Trim());
            }

            // 记录数
            ScanLine(info, ref pos, out start, out length);
            int recdsCount = int.Parse(gbk.GetString(info, start, length));

            // 列计划：只保留文件里存在的列，预计算字节偏移和数字格式
            List<ColPlan> plan = new();
            int offset = 0;
            foreach (FileCol c in bdefine.file_cols)
            {
                if (!fileCols.Contains(c.col_name_eng))
                {
                    continue; // 文件里没有这一列，不占用字节
                }

                decimal divisor = 1;
                for (int k = 0; k < c.col_scale; k++)
                {
                    divisor *= 10;
                }

                plan.Add(new ColPlan
                {
                    Col = c,
                    Offset = offset,
                    Divisor = divisor,
                    Format = "F" + c.col_scale
                });
                offset += c.col_length;
            }

            for (int i = 0; i < recdsCount; i++)
            {
                if (pos >= info.Length)
                {
                    throw new FileFormatException("文件记录数不足，文件可能不完整。");
                }

                int lineStart = pos;
                ScanLine(info, ref pos, out _, out int lineLength);

                if (bdefine.drop)  // 配置为丢弃处理的话，直接扔掉
                {
                    continue;
                }

                // 尝试读取一段数据，一般是一行
                ExpandoObject row = new();
                IDictionary<string, object> item = row;
                foreach (ColPlan p in plan)
                {
                    FileCol c = p.Col;

                    // 按字节偏移取值，缺失的列已在列计划里排除
                    if (lineLength - p.Offset < c.col_length)
                    {
                        throw new FileFormatException(string.Format("第{0}行数据长度不足，请检查文件是否完整或列长度配置是否正确。", i + 1));
                    }

                    // 不显示的过滤掉
                    if (c.col_hidden)
                    {
                        continue;
                    }

                    string colValue = c.col_encoding.GetString(info, lineStart + p.Offset, c.col_length); // 获取值

                    // 如果是数字类型，直接把空格处理掉，减少占用的列宽
                    // OFD文件展示再处理下格式，加上小数点
                    if (c.col_type == "N")
                    {
                        colValue = colValue.Trim();
                        if (c.col_scale > 0 && long.TryParse(colValue, out long raw))
                        {
                            colValue = (raw / p.Divisor).ToString(p.Format, CultureInfo.InvariantCulture);
                        }
                    }

                    item.Add(c.col_name, colValue);
                }

                // 如果是新出现的block，那么构建存放的集合
                if (!blDict.ContainsKey(bdefine))
                {
                    blDict.Add(bdefine, new());
                }
                blDict[bdefine].Add(row);
            }

            return true;
        }

        // 取出一行的字节边界（不含行尾 CR/LF），并把 pos 移到下一行行首
        private static void ScanLine(byte[] buf, ref int pos, out int start, out int length)
        {
            start = pos;
            while (pos < buf.Length && buf[pos] != (byte)'\r' && buf[pos] != (byte)'\n')
            {
                pos++;
            }

            length = pos - start;

            if (pos < buf.Length)
            {
                if (buf[pos] == (byte)'\r' && pos + 1 < buf.Length && buf[pos + 1] == (byte)'\n')
                {
                    pos += 2;
                }
                else
                {
                    pos++;
                }
            }
        }
    }
}
