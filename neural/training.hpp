#pragma once
#include "model.hpp"
#include <random>

namespace wsnn {
struct Example {
    std::vector<Features> rows;
    size_t label;
};

inline Action label(const JsonObject& j) {
    auto t = j.GetNamedString(L"type");
    if (t == L"end") return {};
    int to = field(j,L"to");
    if (t == L"recruit" || t == L"recall")
        return {t == L"recruit" ? Kind::recruit : Kind::recall,0,to,0,0,field(j,L"hire")};
    int from = field(j,L"from");
    if (t == L"move") return {Kind::move,from,to};
    require(t == L"attack", "Unknown label");
    return {Kind::attack,from,to,field(j,L"target"),field(j,L"weapon")};
}

#ifdef WSNN_TACTICS
// Keep all tactical and economic alternatives. Limit ordinary walking
// negatives per training position. Evaluation always uses the full board.
inline void sampleMoves(std::vector<Candidate>& options, const Action& answer, std::mt19937& rng) {
    if (options.size() <= 128) return;
    auto start = std::stable_partition(options.begin(),options.end(),[&](const Candidate& c) {
        return c.action.kind != Kind::move || c.action == answer || c.x[20] || c.x[12];
    });
    if (options.end()-start <= 96) return;
    std::shuffle(start,options.end(),rng);
    options.erase(start+96,options.end());
}
#endif

inline std::vector<Example> dataset(int count, wchar_t** files, std::mt19937* sampler) {
#ifndef WSNN_TACTICS
    (void)sampler;
#endif
    std::vector<Example> examples;
    size_t total = 0;
    for (int i=0; i<count; ++i) {
        std::ifstream input{std::filesystem::path(files[i])};
        require(input.good(),"Cannot open training data");
        std::string line;
        size_t number = 0;
        while (std::getline(input,line)) {
            ++number;
            try {
                auto j = parse(line);
                auto answer = label(j.GetNamedObject(L"choice"));
                auto options = candidates(board(j));
#ifdef WSNN_TACTICS
                if (sampler) sampleMoves(options,answer,*sampler);
#endif
                total += options.size();
                require(total <= 2000000,"Dataset too large for the demonstration trainer");
                Example ex{{},options.size()};
                ex.rows.reserve(options.size());
                for (const auto& candidate : options) {
                    if (candidate.action == answer) ex.label = ex.rows.size();
                    ex.rows.push_back(candidate.x);
                }
                require(ex.label < ex.rows.size(), "Teacher choice outside candidate set");
                examples.push_back(std::move(ex));
            } catch (...) {
                std::wcerr << files[i] << L" line " << number << L"\n";
                throw;
            }
        }
        require(input.eof() && number, "Empty or unreadable dataset");
    }
    require(!examples.empty(),"Expected at least one dataset");
    return examples;
}

struct Stats {
    double loss = 0;
    size_t correct = 0, rows = 0;
};

// One softmax over all candidate logits on a board, including end-turn.
// Subtracting the maximum keeps exponentiation stable on large boards.
inline std::vector<float> probabilities(const Scorer& model, const Example& ex, Stats* stats) {
    std::vector<float> values;
    values.reserve(ex.rows.size());
    for (const auto& x : ex.rows) values.push_back(model.score(x));
    const auto best = std::max_element(values.begin(),values.end());
    const float high = *best, chosen = values[ex.label];
    double sum = 0;
    for (float& value : values) {
        value = std::exp(value - high);
        sum += value;
    }
    if (stats) {
        stats->loss += std::log(sum) + (high - chosen);
        stats->correct += size_t(best-values.begin()) == ex.label;
        stats->rows += values.size();
    }
    for (float& value : values) value /= static_cast<float>(sum);
    return values;
}
inline Stats measure(const Scorer& model, const std::vector<Example>& samples) {
    Stats stats;
    for (const auto& ex : samples) probabilities(model,ex,&stats);
    stats.loss /= samples.size();
    require(std::isfinite(stats.loss),"Non-finite loss");
    return stats;
}

struct Adam {
    std::vector<Neuron> first, second;
    double decay1 = 1, decay2 = 1;
    explicit Adam(size_t width) : first(width), second(width) {}
    void update(Mlp& model, const Example& ex) {
        if (ex.rows.size()==1) return;
        auto error = probabilities(model,ex,nullptr);
        error[ex.label] -= 1;
        decay1 *= 0.9;
        decay2 *= 0.999;
        auto adjust = [&](float& weight, float& m, float& v, float g) {
            m = 0.9f*m + 0.1f*g;
            v = 0.999f*v + 0.001f*g*g;
            weight -= static_cast<float>(0.006*(m/(1-decay1))/(std::sqrt(v/(1-decay2))+1e-8));
        };
        for (size_t h=0; h<model.hidden.size(); ++h) {
            auto& unit = model.hidden[h];
            auto& m = first[h];
            auto& v = second[h];
            Neuron grad{};
            for (size_t i=0; i<ex.rows.size(); ++i) {
                const auto& x = ex.rows[i];
                const float a = unit.activate(x);
                grad.output += error[i]*a;
                const float delta = error[i]*unit.output*(1-a*a);
                grad.bias += delta;
                for (size_t k=0; k<x.size(); ++k) grad.weights[k] += delta*x[k];
            }
            adjust(unit.bias,m.bias,v.bias,grad.bias);
            adjust(unit.output,m.output,v.output,grad.output);
            for (size_t k=0; k<names.size(); ++k)
                adjust(unit.weights[k],m.weights[k],v.weights[k],grad.weights[k]);
        }
    }
};

inline void save(const std::filesystem::path& path, const Mlp& model) {
    require(!std::filesystem::exists(path),"Choose a new output filename");
    std::ofstream out(path,std::ios::binary);
    require(out.good(),"Cannot create model");
    out << std::setprecision(9) << "{\"format\":\"" << format << "\",\"schema\":\"" << schema << "\",\"inputs\":";
    inputs(out);
    out << ",\"weights\":[";
    std::vector<float> bias, output;
    for (const auto& neuron : model.hidden) {
        if (!bias.empty()) out << ',';
        numbers(out,neuron.weights);
        bias.push_back(neuron.bias);
        output.push_back(neuron.output);
    }
    out << "],\"bias\":";
    numbers(out,bias);
    out << ",\"output\":";
    numbers(out,output);
    out << "}\n";
    out.close();
    require(out.good(),"Failed to write model");
}
inline int option(const std::wstring& value, int max) {
    size_t n = 0;
    int result = std::stoi(value,&n);
    require(n == value.size() && result >= 1 && result <= max,"Invalid numeric option");
    return result;
}
inline void trainOrEvaluate(bool fit, int argc, wchar_t** argv) {
    const std::filesystem::path path(argv[2]);
    const int offset = fit ? 5 : 3;
    Mlp model;
    if (!fit) model = load(path);
    const int seed = fit ? option(argv[4],2147483647) : 0;
    std::mt19937 sampler(seed);
    auto samples = dataset(argc-offset,argv+offset,fit ? &sampler : nullptr);
    double initial = 0;
    if (fit) {
        const int epochs = option(argv[3],1000);
        std::mt19937 rng(seed);
        std::uniform_real_distribution<float> init(-0.35f,0.35f);
#ifdef WSNN_TACTICS
        model.hidden.resize(40);
#else
        model.hidden.resize(16);
#endif
        for (auto& unit : model.hidden) {
            for (float& w : unit.weights) w = init(rng);
            unit.output = init(rng);
        }
        initial = measure(model,samples).loss;
        Adam optimizer(model.hidden.size());
        for (int i=0; i<epochs; ++i) {
            std::shuffle(samples.begin(),samples.end(),rng);
            for (const auto& ex : samples) optimizer.update(model,ex);
        }
    }
    auto stats = measure(model,samples);
    if (fit) save(path,model);
    std::cout << "{\"examples\":" << samples.size() << ",\"candidates\":" << stats.rows;
    if (fit) std::cout << ",\"initialLoss\":" << initial;
    std::cout << ",\"loss\":" << stats.loss << ",\"accuracy\":"
              << (double(stats.correct)/samples.size()) << "}\n";
}
} // namespace wsnn
