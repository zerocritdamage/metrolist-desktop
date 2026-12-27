using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

static partial class KuromojiTokenizer
{
    // ------------------------------------------------------------------------
    //  Kuromoji Core Engine Structures
    // ------------------------------------------------------------------------
    sealed class DoubleArrayTrie
    {
        const char TerminatingChar = '\u0001';
        const int TailOffset = 100000000;

        readonly bool compact;
        readonly int[] baseArr;
        readonly int[] checkArr;
        readonly char[] tailArr;

        DoubleArrayTrie(bool compact, int[] baseArr, int[] checkArr, char[] tailArr)
        {
            this.compact = compact;
            this.baseArr = baseArr;
            this.checkArr = checkArr;
            this.tailArr = tailArr;
        }

        public static DoubleArrayTrie Read(string path)
        {
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (BufferedStream bs = new BufferedStream(fs, 65536))
            {
                bool compact = ReadBoolean(bs);
                int baseCheckSize = ReadInt32BE(bs);
                int tailSize = ReadInt32BE(bs);

                byte[] rawBase = ReadExactBytes(bs, baseCheckSize * 4);
                int[] baseArr = new int[baseCheckSize];
                for (int i = 0; i < baseCheckSize; i++)
                    baseArr[i] = (int)Util.ReadU32BE(rawBase, i * 4);

                byte[] rawCheck = ReadExactBytes(bs, baseCheckSize * 4);
                int[] checkArr = new int[baseCheckSize];
                for (int i = 0; i < baseCheckSize; i++)
                    checkArr[i] = (int)Util.ReadU32BE(rawCheck, i * 4);

                byte[] rawTail = ReadExactBytes(bs, tailSize * 2);
                char[] tailArr = new char[tailSize];
                for (int i = 0; i < tailSize; i++)
                    tailArr[i] = (char)((rawTail[i * 2] << 8) | rawTail[i * 2 + 1]);

                return new DoubleArrayTrie(compact, baseArr, checkArr, tailArr);
            }
        }

        // Looks up key[start .. start + len - 1]: returns > 0 on exact match, 0 on prefix match, -1 on mismatch.
        public int Lookup(string text, int start, int len)
        {
            int index = 0;
            int baseVal = 1;
            for (int i = 0; i < len; i++)
            {
                int previous = index;
                char ch = text[start + i];
                if (compact)
                    index = baseVal + ch;
                else
                    index = index + baseVal + ch;

                if (index < 0 || index >= baseArr.Length)
                    return -1;

                baseVal = baseArr[index];
                if (baseVal == 0)
                    return -1;
                if (checkArr[index] != previous)
                    return -1;
                if (baseVal >= TailOffset)
                    return MatchTail(baseVal, index, text, start + i + 1, len - (i + 1));
            }

            int endIndex = compact ? (baseVal + TerminatingChar) : (index + baseVal + TerminatingChar);
            if (endIndex < 0 || endIndex >= checkArr.Length)
                return 0;
            return checkArr[endIndex] == index ? index : 0;
        }

        int MatchTail(int baseVal, int index, string text, int remStart, int remLen)
        {
            int posInTail = baseVal - TailOffset;
            if (posInTail < 0 || posInTail + remLen >= tailArr.Length)
                return -1;
            for (int i = 0; i < remLen; i++)
            {
                if (text[remStart + i] != tailArr[posInTail + i])
                    return -1;
            }
            return tailArr[posInTail + remLen] == TerminatingChar ? index : 0;
        }
    }

    sealed class StringValueMapBuffer
    {
        readonly byte[] buf;

        public StringValueMapBuffer(string path)
        {
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (BufferedStream bs = new BufferedStream(fs, 65536))
                buf = ReadByteBuffer(bs);
        }

        public string Get(int i)
        {
            int metaOff = i * 4 + 4;
            if (metaOff < 0 || metaOff + 4 > buf.Length) return "*";
            int addr = (int)Util.ReadU32BE(buf, metaOff);
            if (addr < 0 || addr + 2 > buf.Length) return "*";
            int len = (ushort)ReadInt16BE(buf, addr);
            if (len == 0) return "";
            if (addr + 2 + len > buf.Length) return "*";
            return Encoding.UTF8.GetString(buf, addr + 2, len);
        }
    }

    sealed class WordIdMap
    {
        static readonly int[] Empty = new int[0];
        readonly int[] indices;
        readonly int[] wordIds;

        public WordIdMap(string path)
        {
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (BufferedStream bs = new BufferedStream(fs, 65536))
            {
                indices = ReadIntArray(bs);
                wordIds = ReadIntArray(bs);
            }
        }

        public int[] Lookup(int sourceId)
        {
            if (sourceId < 0 || sourceId >= indices.Length) return Empty;
            int idx = indices[sourceId];
            if (idx < 0 || idx >= wordIds.Length) return Empty;
            int count = wordIds[idx];
            if (count <= 0 || idx + 1 + count > wordIds.Length) return Empty;
            int[] res = new int[count];
            Array.Copy(wordIds, idx + 1, res, 0, count);
            return res;
        }
    }

    interface IDictionary
    {
        int GetLeftId(int wordId);
        int GetRightId(int wordId);
        int GetWordCost(int wordId);
        string GetFeature(int wordId, int field);
    }

    sealed class TokenInfoDictionary : IDictionary
    {
        readonly byte[] buf;
        readonly int tokenInfoCount;
        readonly int posInfoCount;
        readonly int featureCount;
        readonly int entrySize;
        readonly StringValueMapBuffer posValues;
        readonly StringValueMapBuffer stringValues;
        readonly WordIdMap wordIdMap;

        public TokenInfoDictionary(string dir)
        {
            using (FileStream fs = new FileStream(Path.Combine(dir, "tokenInfoDictionary.bin"), FileMode.Open, FileAccess.Read, FileShare.Read))
            using (BufferedStream bs = new BufferedStream(fs, 65536))
                buf = ReadByteBuffer(bs);

            tokenInfoCount = (int)Util.ReadU32BE(buf, 8);
            posInfoCount = (int)Util.ReadU32BE(buf, 12);
            featureCount = (int)Util.ReadU32BE(buf, 16);
            entrySize = tokenInfoCount * 2 + posInfoCount + featureCount * 4;

            stringValues = new StringValueMapBuffer(Path.Combine(dir, "tokenInfoFeaturesMap.bin"));
            posValues = new StringValueMapBuffer(Path.Combine(dir, "tokenInfoPartOfSpeechMap.bin"));
            wordIdMap = new WordIdMap(Path.Combine(dir, "tokenInfoTargetMap.bin"));
        }

        public int[] LookupWordIds(int sourceId) { return wordIdMap.Lookup(sourceId); }

        int Pos(int wordId) { return wordId * entrySize + 20; }

        public int GetLeftId(int wordId) { return ReadInt16BE(buf, Pos(wordId)); }
        public int GetRightId(int wordId) { return ReadInt16BE(buf, Pos(wordId) + 2); }
        public int GetWordCost(int wordId) { return ReadInt16BE(buf, Pos(wordId) + 4); }

        public string GetFeature(int wordId, int field)
        {
            int p = Pos(wordId);
            if (posInfoCount > 0)
            {
                if (field < posInfoCount)
                {
                    int fId = buf[p + tokenInfoCount * 2 + field];
                    return posValues.Get(fId);
                }
                int strId = (int)Util.ReadU32BE(buf, p + tokenInfoCount * 2 + posInfoCount + (field - posInfoCount) * 4);
                return stringValues.Get(strId);
            }
            else
            {
                int posLen = tokenInfoCount - 3;
                if (field < posLen)
                {
                    int fId = ReadInt16BE(buf, p + (3 + field) * 2);
                    return posValues.Get(fId);
                }
                int strId = (int)Util.ReadU32BE(buf, p + tokenInfoCount * 2 + (field - posLen) * 4);
                return stringValues.Get(strId);
            }
        }
    }

    sealed class ConnectionCosts
    {
        readonly int size;
        readonly short[] costs;

        public ConnectionCosts(string path)
        {
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (BufferedStream bs = new BufferedStream(fs, 65536))
            {
                size = ReadInt32BE(bs);
                byte[] raw = ReadByteBuffer(bs);
                int count = raw.Length / 2;
                costs = new short[count];
                for (int i = 0; i < count; i++)
                    costs[i] = ReadInt16BE(raw, i * 2);
            }
        }

        public int Get(int forwardId, int backwardId)
        {
            return costs[backwardId + forwardId * size];
        }
    }

    sealed class CharacterDefinitions
    {
        public const int Invoke = 0;
        public const int Group = 1;

        readonly int[][] categoryDefinitions;
        readonly int[][] codepointMappings;
        readonly int[] defaultCategory;

        public CharacterDefinitions(string path)
        {
            string[] symbols;
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (BufferedStream bs = new BufferedStream(fs, 65536))
            {
                categoryDefinitions = ReadSparseIntArray2D(bs);
                codepointMappings = ReadSparseIntArray2D(bs);
                symbols = ReadStringArray(bs);
            }
            int defIdx = 0;
            for (int i = 0; i < symbols.Length; i++)
            {
                if (symbols[i] == "DEFAULT") { defIdx = i; break; }
            }
            defaultCategory = new int[] { defIdx };
        }

        public int[] LookupCategories(char c)
        {
            if (c < codepointMappings.Length && codepointMappings[c] != null)
                return codepointMappings[c];
            return defaultCategory;
        }

        public int[] LookupDefinition(int category)
        {
            return categoryDefinitions[category];
        }
    }

    sealed class UnknownDictionary : IDictionary
    {
        const int TotalFeatures = 9;

        readonly CharacterDefinitions charDefs;
        readonly int[][] costs;
        readonly int[][] entries;
        readonly string[][] features;

        public UnknownDictionary(string path, CharacterDefinitions charDefs)
        {
            this.charDefs = charDefs;
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (BufferedStream bs = new BufferedStream(fs, 65536))
            {
                costs = ReadIntArray2D(bs);
                entries = ReadIntArray2D(bs);
                features = ReadStringArray2D(bs);
            }
        }

        public CharacterDefinitions CharacterDefinitions { get { return charDefs; } }
        public int[] LookupWordIds(int categoryId) { return entries[categoryId]; }
        public int GetLeftId(int wordId) { return costs[wordId][0]; }
        public int GetRightId(int wordId) { return costs[wordId][1]; }
        public int GetWordCost(int wordId) { return costs[wordId][2]; }

        public string GetFeature(int wordId, int field)
        {
            string[] f = features[wordId];
            return field < f.Length ? f[field] : "*";
        }
    }

    enum NodeType { Known, Unknown, BosEos }

    sealed class ViterbiNode
    {
        public readonly int WordId;
        public readonly string Surface;
        public readonly int LeftId;
        public readonly int RightId;
        public readonly int WordCost;
        public readonly int StartIndex;
        public readonly NodeType Type;

        public int PathCost;
        public ViterbiNode LeftNode;

        public ViterbiNode(int wordId, string surface, int leftId, int rightId, int wordCost, int startIndex, NodeType type)
        {
            WordId = wordId;
            Surface = surface;
            LeftId = leftId;
            RightId = rightId;
            WordCost = wordCost;
            StartIndex = startIndex;
            Type = type;
        }

        public ViterbiNode(int wordId, string surface, IDictionary dict, int startIndex, NodeType type)
            : this(wordId, surface, dict.GetLeftId(wordId), dict.GetRightId(wordId), dict.GetWordCost(wordId), startIndex, type)
        {
        }
    }

    sealed class ViterbiLattice
    {
        public readonly ViterbiNode[][] StartIndexArr;
        public readonly ViterbiNode[][] EndIndexArr;
        public readonly int[] StartSizeArr;
        public readonly int[] EndSizeArr;
        readonly int dimension;

        public ViterbiLattice(int dimension)
        {
            this.dimension = dimension;
            StartIndexArr = new ViterbiNode[dimension][];
            EndIndexArr = new ViterbiNode[dimension][];
            StartSizeArr = new int[dimension];
            EndSizeArr = new int[dimension];
        }

        public void AddBos()
        {
            AddNode(new ViterbiNode(-1, "BOS", 0, 0, 0, -1, NodeType.BosEos), 0, 1);
        }

        public void AddEos()
        {
            AddNode(new ViterbiNode(-1, "EOS", 0, 0, 0, dimension - 1, NodeType.BosEos), dimension - 1, 0);
        }

        public void AddNode(ViterbiNode node, int start, int end)
        {
            AddTo(node, start, StartIndexArr, StartSizeArr);
            AddTo(node, end, EndIndexArr, EndSizeArr);
        }

        public bool TokenEndsAt(int startIndex)
        {
            return EndSizeArr[startIndex + 1] != 0;
        }

        static void AddTo(ViterbiNode node, int index, ViterbiNode[][] arr, int[] sizes)
        {
            int count = sizes[index];
            if (count == 0)
            {
                arr[index] = new ViterbiNode[10];
            }
            else if (arr[index].Length <= count)
            {
                ViterbiNode[] grown = new ViterbiNode[arr[index].Length * 2];
                Array.Copy(arr[index], grown, arr[index].Length);
                arr[index] = grown;
            }
            arr[index][count] = node;
            sizes[index] = count + 1;
        }
    }

    sealed class Engine
    {
        const int FieldPos1 = 0;
        const int FieldPos2 = 1;
        const int FieldReading = 7;
        const int FieldPronunciation = 8;

        readonly DoubleArrayTrie trie;
        readonly TokenInfoDictionary dict;
        readonly ConnectionCosts costs;
        readonly CharacterDefinitions charDefs;
        readonly UnknownDictionary unkDict;

        Engine(DoubleArrayTrie trie, TokenInfoDictionary dict, ConnectionCosts costs, CharacterDefinitions charDefs, UnknownDictionary unkDict)
        {
            this.trie = trie;
            this.dict = dict;
            this.costs = costs;
            this.charDefs = charDefs;
            this.unkDict = unkDict;
        }

        public static Engine Load(string dir)
        {
            DoubleArrayTrie trie = DoubleArrayTrie.Read(Path.Combine(dir, "doubleArrayTrie.bin"));
            TokenInfoDictionary dict = new TokenInfoDictionary(dir);
            ConnectionCosts costs = new ConnectionCosts(Path.Combine(dir, "connectionCosts.bin"));
            CharacterDefinitions charDefs = new CharacterDefinitions(Path.Combine(dir, "characterDefinitions.bin"));
            UnknownDictionary unkDict = new UnknownDictionary(Path.Combine(dir, "unknownDictionary.bin"), charDefs);
            return new Engine(trie, dict, costs, charDefs, unkDict);
        }

        public List<KuromojiToken> Tokenize(string text)
        {
            int textLength = text.Length;
            if (textLength == 0) return new List<KuromojiToken>();

            ViterbiLattice lattice = BuildLattice(text, textLength);
            Search(lattice);

            ViterbiNode node = lattice.EndIndexArr[0][0]; // EOS
            List<ViterbiNode> reversed = new List<ViterbiNode>();
            while (true)
            {
                ViterbiNode left = node.LeftNode;
                if (left == null) break;
                if (left.Type != NodeType.BosEos)
                    reversed.Add(left);
                node = left;
            }

            List<KuromojiToken> result = new List<KuromojiToken>(reversed.Count);
            for (int i = reversed.Count - 1; i >= 0; i--)
            {
                ViterbiNode vn = reversed[i];
                IDictionary d = vn.Type == NodeType.Known ? (IDictionary)dict : (IDictionary)unkDict;
                KuromojiToken tok = new KuromojiToken();
                tok.Surface = vn.Surface;
                tok.Start = vn.StartIndex;
                tok.Length = vn.Surface.Length;
                tok.Pos1 = d.GetFeature(vn.WordId, FieldPos1);
                tok.Pos2 = d.GetFeature(vn.WordId, FieldPos2);
                tok.Reading = d.GetFeature(vn.WordId, FieldReading);
                tok.Pronunciation = d.GetFeature(vn.WordId, FieldPronunciation);
                tok.IsKnown = vn.Type == NodeType.Known;
                result.Add(tok);
            }
            return result;
        }

        ViterbiLattice BuildLattice(string text, int textLength)
        {
            ViterbiLattice lattice = new ViterbiLattice(textLength + 2);
            lattice.AddBos();

            int unknownWordEndIndex = -1;
            for (int startIndex = 0; startIndex < textLength; startIndex++)
            {
                if (!lattice.TokenEndsAt(startIndex)) continue;

                bool found = false;
                int rem = textLength - startIndex;
                for (int len = 1; len <= rem; len++)
                {
                    int res = trie.Lookup(text, startIndex, len);
                    if (res > 0)
                    {
                        found = true;
                        string surface = text.Substring(startIndex, len);
                        int[] wordIds = dict.LookupWordIds(res);
                        for (int w = 0; w < wordIds.Length; w++)
                        {
                            ViterbiNode node = new ViterbiNode(wordIds[w], surface, dict, startIndex, NodeType.Known);
                            lattice.AddNode(node, startIndex + 1, startIndex + 1 + len);
                        }
                    }
                    else if (res < 0)
                    {
                        break;
                    }
                }

                if (unknownWordEndIndex <= startIndex)
                {
                    int[] categories = charDefs.LookupCategories(text[startIndex]);
                    for (int c = 0; c < categories.Length; c++)
                    {
                        int category = categories[c];
                        int[] def = charDefs.LookupDefinition(category);
                        int unknownLen = 0;
                        if (def[CharacterDefinitions.Invoke] == 1 || !found)
                        {
                            unknownLen = 1;
                            if (def[CharacterDefinitions.Group] != 0)
                            {
                                for (int j = 1; j < rem; j++)
                                {
                                    int[] nextCats = charDefs.LookupCategories(text[startIndex + j]);
                                    if (nextCats != null && c < nextCats.Length && category == nextCats[c])
                                        unknownLen++;
                                    else
                                        break;
                                }
                            }
                        }

                        if (unknownLen > 0)
                        {
                            string unkWord = text.Substring(startIndex, unknownLen);
                            int[] wordIds = unkDict.LookupWordIds(category);
                            for (int w = 0; w < wordIds.Length; w++)
                            {
                                ViterbiNode node = new ViterbiNode(wordIds[w], unkWord, unkDict, startIndex, NodeType.Unknown);
                                lattice.AddNode(node, startIndex + 1, startIndex + 1 + unknownLen);
                            }
                            unknownWordEndIndex = startIndex + unknownLen;
                        }
                    }
                }
            }

            lattice.AddEos();
            return lattice;
        }

        void Search(ViterbiLattice lattice)
        {
            ViterbiNode[][] startIndexArr = lattice.StartIndexArr;
            ViterbiNode[][] endIndexArr = lattice.EndIndexArr;
            int[] startSizes = lattice.StartSizeArr;
            int[] endSizes = lattice.EndSizeArr;

            for (int i = 1; i < startIndexArr.Length; i++)
            {
                int startCnt = startSizes[i];
                int endCnt = endSizes[i];
                if (startCnt == 0 || endCnt == 0) continue;

                ViterbiNode[] startNodes = startIndexArr[i];
                ViterbiNode[] endNodes = endIndexArr[i];
                for (int s = 0; s < startCnt; s++)
                {
                    ViterbiNode node = startNodes[s];
                    int backwardId = node.LeftId;
                    int wordCost = node.WordCost;
                    int leastPathCost = int.MaxValue;
                    ViterbiNode bestLeft = null;

                    for (int e = 0; e < endCnt; e++)
                    {
                        ViterbiNode leftNode = endNodes[e];
                        if (leftNode.PathCost == int.MaxValue) continue;
                        int pathCost = leftNode.PathCost + costs.Get(leftNode.RightId, backwardId) + wordCost;
                        if (pathCost < leastPathCost)
                        {
                            leastPathCost = pathCost;
                            bestLeft = leftNode;
                        }
                    }
                    node.PathCost = leastPathCost;
                    node.LeftNode = bestLeft;
                }
            }
        }
    }
}
